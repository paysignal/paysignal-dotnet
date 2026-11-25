using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using PaySignal.Setup;
using PaySignal.Stripe;
using PaySignal.Tests.Stripe.TestSupport;

namespace PaySignal.Tests.Stripe;

public class StripeSetupCheckTests
{
    private const string List = "GET /v1/webhook_endpoints?limit=100";
    private static readonly SetupCheckContext Context = new("/paysignal/webhook/stripe", "app.example.com");

    private static JsonObject Endpoint(
        string id = "we_1",
        string url = "https://app.example.com/paysignal/webhook/stripe",
        string status = "enabled",
        bool livemode = false,
        string? apiVersion = StripeApiClient.ApiVersion,
        string[]? events = null) => new()
        {
            ["id"] = id,
            ["object"] = "webhook_endpoint",
            ["description"] = $"Endpoint {id}",
            ["url"] = url,
            ["status"] = status,
            ["livemode"] = livemode,
            ["api_version"] = apiVersion,
            ["enabled_events"] = new JsonArray((events ?? [.. StripeEvents.MappedEvents]).Select(e => (JsonNode)e).ToArray()),
        };

    private static string Page(params JsonObject[] endpoints) => new JsonObject
    {
        ["object"] = "list",
        ["data"] = new JsonArray(endpoints.Select(e => (JsonNode)e).ToArray()),
        ["has_more"] = false,
    }.ToJsonString();

    private static Task<SetupReport> Check(StripeHttp http, Action<StripeOptions>? configure = null) =>
        new StripeSetupCheck(http, Options.Create(StripeTestHost.Options(configure))).CheckAsync(Context);

    private static SetupFinding Setting(SetupReport report, string title) => report.Settings.Single(f => f.Title == title);

    private static SetupFinding Finding(SetupDestination destination, string title) => destination.Findings.Single(f => f.Title == title);

    [Fact]
    public async Task without_a_key_nothing_at_stripe_is_read_and_the_page_says_why()
    {
        var http = new StripeHttp();

        var report = await Check(http, options => options.SecretKey = null);

        Setting(report, "Secret key").Status.Should().Be(SetupStatus.Problem);
        report.Destinations.Should().BeEmpty();
        http.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("sk_test_51abc", "a secret key for test mode")]
    [InlineData("rk_live_51abc", "a restricted key for live")]
    public async Task the_key_is_described_by_its_kind_and_mode_and_never_shown(string key, string described)
    {
        var report = await Check(new StripeHttp().On(List, Page()), options => options.SecretKey = key);

        var finding = Setting(report, "Secret key");
        finding.Status.Should().Be(SetupStatus.Ok);
        finding.Detail.Should().Contain(described).And.NotContain(key);
    }

    [Fact]
    public async Task the_webhook_secret_is_said_to_be_set_but_not_checkable()
    {
        var report = await Check(new StripeHttp().On(List, Page(Endpoint())));

        var finding = Setting(report, "Webhook secret");
        finding.Status.Should().Be(SetupStatus.Info);
        finding.Detail.Should().Contain("can't be checked").And.Contain("mismatch rejections in Deliveries");
        report.Destinations.Single().UsesThisSecret.Should().BeFalse();
        Finding(report.Destinations.Single(), "Secret").Status.Should().Be(SetupStatus.Info);
    }

    [Fact]
    public async Task a_missing_webhook_secret_or_signing_key_is_a_problem()
    {
        var report = await Check(new StripeHttp().On(List, Page()), options =>
        {
            options.WebhookSecret = null;
            options.CheckoutSigningKey = null;
        });

        Setting(report, "Webhook secret").Status.Should().Be(SetupStatus.Problem);
        Setting(report, "Checkout signing key").Status.Should().Be(SetupStatus.Problem);
    }

    [Fact]
    public async Task with_no_endpoint_pointing_here_the_page_lists_where_the_others_point()
    {
        var report = await Check(new StripeHttp().On(List, Page(Endpoint(url: "https://other.example.com/hooks/stripe"))));

        var finding = Setting(report, "Endpoints");
        finding.Status.Should().Be(SetupStatus.Problem);
        finding.Items.Should().Equal("https://other.example.com/hooks/stripe");
        report.Destinations.Should().BeEmpty();
    }

    [Fact]
    public async Task an_endpoint_is_found_by_its_path_whatever_prefix_a_gateway_strips()
    {
        var report = await Check(new StripeHttp().On(List, Page(
            Endpoint("we_stage", "https://api.example.com/prod/paysignal/webhook/stripe/"),
            Endpoint("we_lookalike", "https://api.example.com/x-paysignal/webhook/stripe"))));

        report.Destinations.Select(d => d.Id).Should().Equal("we_stage");
    }

    [Fact]
    public async Task a_well_set_endpoint_has_nothing_to_fix()
    {
        var report = await Check(new StripeHttp().On(List, Page(Endpoint())));

        var destination = report.Destinations.Single();
        destination.AtThisHost.Should().BeTrue();
        destination.Findings.Should().NotContain(f => f.Status == SetupStatus.Problem || f.Status == SetupStatus.Warning);
        Setting(report, "Endpoints").Status.Should().Be(SetupStatus.Ok);
    }

    [Fact]
    public async Task a_disabled_endpoint_in_the_wrong_mode_missing_events_is_a_problem_for_each()
    {
        var report = await Check(new StripeHttp().On(List, Page(
            Endpoint(status: "disabled", livemode: true, events: ["checkout.session.completed", "invoice.paid", "payment_intent.created"]))));

        var destination = report.Destinations.Single();
        Finding(destination, "Enabled").Status.Should().Be(SetupStatus.Problem);
        Finding(destination, "Mode").Detail.Should().Be("Live, but the key is for test mode.");
        Finding(destination, "Events").Items.Should().HaveCount(StripeEvents.MappedEvents.Count - 2).And.Contain("charge.refunded");
        Finding(destination, "Other events").Items.Should().Equal("payment_intent.created");
    }

    [Fact]
    public async Task an_endpoint_subscribed_to_every_event_gets_the_mapped_ones()
    {
        var report = await Check(new StripeHttp().On(List, Page(Endpoint(events: ["*"]))));

        var destination = report.Destinations.Single();
        Finding(destination, "Events").Status.Should().Be(SetupStatus.Ok);
        Finding(destination, "Other events").Status.Should().Be(SetupStatus.Info);
    }

    [Theory]
    [InlineData(null, "the account's default version")]
    [InlineData("2025-09-30.clover", "Sends version 2025-09-30.clover payloads")]
    public async Task an_endpoint_on_another_api_version_is_a_warning(string? version, string said)
    {
        var report = await Check(new StripeHttp().On(List, Page(Endpoint(apiVersion: version))));

        var finding = Finding(report.Destinations.Single(), "API version");
        finding.Status.Should().Be(SetupStatus.Warning);
        finding.Detail.Should().Contain(said).And.Contain(StripeApiClient.ApiVersion);
    }

    [Fact]
    public async Task a_refused_or_unreachable_stripe_is_a_finding_not_an_exception()
    {
        var refused = await Check(new StripeHttp().On(List, HttpStatusCode.Forbidden, """{"error":{"message":"no"}}"""));
        var unreachable = await Check(new StripeHttp().Fail(List, new HttpRequestException("connection refused")));

        Setting(refused, "Endpoints").Detail.Should().Contain("403").And.Contain(StripeEndpoints.ReadPermission);
        Setting(unreachable, "Endpoints").Detail.Should().Contain("Could not reach Stripe");
    }
}
