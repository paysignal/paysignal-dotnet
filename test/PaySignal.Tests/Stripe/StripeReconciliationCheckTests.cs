using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using PaySignal.Log;
using PaySignal.Reconciliation;
using PaySignal.Setup;
using PaySignal.Stripe;
using PaySignal.Tests.Stripe.TestSupport;

namespace PaySignal.Tests.Stripe;

public class StripeReconciliationCheckTests
{
    private const string Endpoints = "GET /v1/webhook_endpoints?limit=100";
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly SetupCheckContext Context = new("/paysignal/webhook/stripe", "app.example.com");

    private static readonly string Types = string.Concat(StripeEvents.MappedEvents.Select(name => $"&types[]={name}"));
    private static readonly string Since = (Now - StripeReconciliationCheck.Window).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
    private static readonly string EventsList = $"GET /v1/events?limit=100{Types}&created[gte]={Since}";
    private static readonly string FailedList = $"{EventsList}&delivery_success=false";

    private static string Page(params JsonObject[] items) => new JsonObject
    {
        ["object"] = "list",
        ["data"] = new JsonArray(items.Select(i => (JsonNode)i).ToArray()),
        ["has_more"] = false,
    }.ToJsonString();

    private static JsonObject Endpoint(string url = "https://app.example.com/paysignal/webhook/stripe") => new()
    {
        ["id"] = "we_1",
        ["description"] = "The app",
        ["url"] = url,
    };

    private static JsonObject Event(string id, DateTimeOffset created, string type = "invoice.paid", int pending = 0) => new()
    {
        ["id"] = id,
        ["object"] = "event",
        ["type"] = type,
        ["created"] = created.ToUnixTimeSeconds(),
        ["pending_webhooks"] = pending,
    };

    private static StripeHttp Http(JsonObject[] events, JsonObject[]? failed = null, JsonObject[]? endpoints = null) => new StripeHttp()
        .On(Endpoints, Page(endpoints ?? [Endpoint()]))
        .On(EventsList, Page(events))
        .On(FailedList, Page(failed ?? []));

    private static Task<ReconciliationReport> Check(StripeHttp http, InMemoryWebhookLog? log = null, Action<StripeOptions>? configure = null) =>
        new StripeReconciliationCheck(http, Options.Create(StripeTestHost.Options(configure)), new FixedTime(Now))
            .CheckAsync(Context, log ?? new InMemoryWebhookLog());

    private static WebhookLogEntry Entry(DateTimeOffset at, DeliveryOutcome outcome, string? eventId = null, string provider = "stripe") =>
        new(Guid.NewGuid().ToString("N"), provider, at, outcome) { EventId = eventId, EventType = "invoice.paid" };

    private static InMemoryWebhookLog LogWith(params WebhookLogEntry[] entries)
    {
        var log = new InMemoryWebhookLog();
        foreach (var entry in entries)
            log.WriteAsync(entry).GetAwaiter().GetResult();
        return log;
    }

    [Fact]
    public async Task an_event_that_reached_the_log_is_not_flagged()
    {
        var report = await Check(Http([Event("evt_1", Now.AddHours(-2))]), LogWith(Entry(Now.AddHours(-2), DeliveryOutcome.Accepted, "evt_1")));

        report.Flags.Should().BeEmpty();
        report.Findings.Should().ContainSingle(f => f.Title == "This app's endpoint" && f.Status == SetupStatus.Ok);
    }

    [Fact]
    public async Task an_event_missing_from_the_log_that_stripe_failed_to_deliver_says_so()
    {
        var report = await Check(Http([Event("evt_1", Now.AddHours(-2))], failed: [Event("evt_1", Now.AddHours(-2))]));

        var flag = report.Flags.Should().ContainSingle().Subject;
        flag.Kind.Should().Be(ReconciliationFlagKind.EventNeverSent);
        flag.EventId.Should().Be("evt_1");
        flag.Detail.Should().StartWith("Stripe reports a failed delivery");
    }

    [Fact]
    public async Task an_event_stripe_is_still_trying_to_deliver_counts_as_a_failed_delivery()
    {
        var report = await Check(Http([Event("evt_1", Now.AddHours(-2), pending: 1)]));

        report.Flags.Should().ContainSingle().Which.Detail.Should().StartWith("Stripe reports a failed delivery");
    }

    [Fact]
    public async Task an_event_missing_from_the_log_that_stripe_delivered_elsewhere_points_at_the_subscription()
    {
        var report = await Check(Http([Event("evt_1", Now.AddHours(-2))]));

        report.Flags.Should().ContainSingle().Which.Detail.Should().Contain("probably not subscribed to this event type");
    }

    [Fact]
    public async Task an_event_too_recent_to_have_arrived_is_not_flagged()
    {
        var report = await Check(Http([Event("evt_1", Now.AddMinutes(-2))]));

        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task rejected_and_failed_deliveries_come_from_the_log_and_another_providers_do_not()
    {
        var log = LogWith(
            Entry(Now.AddMinutes(-30), DeliveryOutcome.Rejected) with { Detail = "signature did not match the configured secret" },
            Entry(Now.AddMinutes(-20), DeliveryOutcome.HandlerFailed, "evt_2") with { Handlers = [new HandlerOutcome("GrantAccess", false)] },
            Entry(Now.AddMinutes(-10), DeliveryOutcome.Rejected, provider: "paddle"));

        var report = await Check(Http([]), log);

        report.Flags.Select(f => f.Kind).Should().Equal(ReconciliationFlagKind.HandlerFailed, ReconciliationFlagKind.Rejected);
        report.Flags[0].Detail.Should().Be("GrantAccess failed, so Stripe was asked to redeliver.");
    }

    [Fact]
    public async Task with_no_endpoint_pointing_here_nothing_is_reconciled()
    {
        var http = new StripeHttp().On(Endpoints, Page(Endpoint("https://other.example.com/hooks")));

        var report = await Check(http);

        report.Findings.Should().ContainSingle(f => f.Status == SetupStatus.Problem).Which.Detail.Should().Contain("Fix Setup first");
        report.Flags.Should().BeEmpty();
        http.Lines.Should().Equal(Endpoints);
    }

    [Fact]
    public async Task without_a_key_or_with_stripe_refusing_the_report_says_why()
    {
        var noKey = await Check(new StripeHttp(), configure: options => options.SecretKey = null);
        var refused = await Check(new StripeHttp()
            .On(Endpoints, Page(Endpoint()))
            .On(EventsList, HttpStatusCode.Forbidden, """{"error":{"message":"no"}}"""));

        noKey.Findings.Single().Detail.Should().Contain("SecretKey is not set");
        refused.Findings.Single().Detail.Should().Contain("403").And.Contain(StripeReconciliationCheck.EventsPermission);
    }

    [Fact]
    public async Task a_capped_event_list_makes_the_report_incomplete()
    {
        var capped = new JsonObject
        {
            ["object"] = "list",
            ["data"] = new JsonArray(Event("evt_0", Now.AddHours(-1))),
            ["has_more"] = true,
        }.ToJsonString();
        var http = new StripeHttp().On(Endpoints, Page(Endpoint())).On(EventsList, capped).On(FailedList, Page());
        for (var page = 1; page < StripeApiClient.MaxListPages; page++)
            http.On($"GET /v1/events?limit=100&starting_after=evt_0{Types}&created[gte]={Since}", capped);

        var report = await Check(http, LogWith(Entry(Now.AddHours(-1), DeliveryOutcome.Accepted, "evt_0")));

        report.Findings.Should().Contain(f => f.Title == "Stripe's events" && f.Status == SetupStatus.Warning);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
