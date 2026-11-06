using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using PaySignal.Log;
using PaySignal.Paddle;
using PaySignal.Reconciliation;
using PaySignal.Setup;
using PaySignal.Tests.Paddle.TestSupport;

namespace PaySignal.Tests.Paddle;

public class PaddleReconciliationCheckTests
{
    private const string Secret = "pdl_ntfset_01local_secret";
    private const string OtherSecret = "pdl_ntfset_01pre_secret";

    private static readonly DateTimeOffset Now = new(2026, 9, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly SetupCheckContext Context = new("/paysignal/webhook/paddle", "my-local.codesense.dev");

    private static JsonObject Destination(string id = "ntfset_01local", string secret = Secret) => new()
    {
        ["id"] = id,
        ["description"] = $"Destination {id}",
        ["type"] = "url",
        ["destination"] = "https://my-local.codesense.dev/paysignal/webhook/paddle",
        ["endpoint_secret_key"] = secret,
    };

    private static string Page(params JsonObject[] items) => PageOf(hasMore: false, items);

    private static string PageOf(bool hasMore, params JsonObject[] items) => new JsonObject
    {
        ["data"] = new JsonArray(items.Select(i => (JsonNode)i).ToArray()),
        ["meta"] = new JsonObject { ["pagination"] = new JsonObject { ["has_more"] = hasMore } },
    }.ToJsonString();

    /// <summary>Queues Paddle's list as many pages, each saying there is more, as the client reads before it stops.</summary>
    private static RoutedPaddleHttp OnCappedList(RoutedPaddleHttp http, string path, Func<int, JsonObject> item)
    {
        for (var page = 0; page < PaddleApiClient.MaxListPages; page++)
            http.On(path, HttpStatusCode.OK, PageOf(hasMore: true, item(page)));
        return http;
    }

    private static JsonObject Event(string eventId, DateTimeOffset occurredAt, string type = "transaction.completed") => new()
    {
        ["event_id"] = eventId,
        ["event_type"] = type,
        ["occurred_at"] = occurredAt.ToString("O"),
    };

    private static JsonObject Notification(
        string eventId, string status, DateTimeOffset? deliveredAt, string type = "transaction.completed", DateTimeOffset? occurredAt = null) => new()
        {
            ["id"] = $"ntf_{eventId}",
            ["type"] = type,
            ["status"] = status,
            ["occurred_at"] = (occurredAt ?? deliveredAt ?? Now.AddHours(-1)).ToString("O"),
            ["delivered_at"] = deliveredAt?.ToString("O"),
            ["payload"] = new JsonObject { ["event_id"] = eventId, ["event_type"] = type },
        };

    private static PaddleReconciliationCheck Check(RoutedPaddleHttp http, string secret = Secret) =>
        new(http, Options.Create(new PaddleOptions { ApiUrl = "https://sandbox-api.paddle.com", ApiKey = "pdl_sdbx_apikey", WebhookSecret = secret }),
            new FixedTimeProvider(Now));

    private static InMemoryWebhookLog LogWith(params WebhookLogEntry[] entries)
    {
        var log = new InMemoryWebhookLog();
        foreach (var entry in entries)
            log.WriteAsync(entry).GetAwaiter().GetResult();
        return log;
    }

    private static WebhookLogEntry Entry(
        DateTimeOffset receivedAt, DeliveryOutcome outcome, string? eventId = null, string provider = "paddle") =>
        new(Guid.NewGuid().ToString("N"), provider, receivedAt, outcome) { EventId = eventId };

    // ── Finding this app's destination ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task without_a_key_nothing_is_asked_of_paddle()
    {
        var http = new RoutedPaddleHttp();
        var check = new PaddleReconciliationCheck(
            http, Options.Create(new PaddleOptions { ApiKey = null }), new FixedTimeProvider(Now));

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Findings.Should().ContainSingle(f => f.Status == SetupStatus.Problem);
        report.Flags.Should().BeEmpty();
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task with_no_destination_signing_this_apps_secret_it_stops_before_events_or_notifications()
    {
        var http = new RoutedPaddleHttp().On("/notification-settings", HttpStatusCode.OK, Page(Destination(secret: OtherSecret)));
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Findings.Should().ContainSingle(f => f.Title == "This app's destination" && f.Status == SetupStatus.Problem);
        report.Flags.Should().BeEmpty();
        http.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task with_more_than_one_destination_signing_this_apps_secret_it_also_stops()
    {
        var http = new RoutedPaddleHttp().On(
            "/notification-settings", HttpStatusCode.OK, Page(Destination(id: "ntfset_01a"), Destination(id: "ntfset_01b")));
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Findings.Should().ContainSingle(f => f.Title == "This app's destination" && f.Status == SetupStatus.Problem);
        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task destinations_unreachable_is_a_finding_not_an_exception()
    {
        var http = new RoutedPaddleHttp().On("/notification-settings", HttpStatusCode.Forbidden, """{"error":{"code":"forbidden"}}""");
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Findings.Should().ContainSingle(f => f.Status == SetupStatus.Problem);
        report.Flags.Should().BeEmpty();
    }

    // ── Cross-referencing ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task an_event_with_no_notification_at_all_is_flagged_as_never_sent()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page(Event("evt_1", Now.AddHours(-1))))
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        var flag = report.Flags.Should().ContainSingle().Subject;
        flag.Kind.Should().Be(ReconciliationFlagKind.EventNeverSent);
        flag.EventId.Should().Be("evt_1");
    }

    [Fact]
    public async Task an_event_that_happened_moments_ago_is_not_flagged_yet()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page(Event("evt_1", Now.AddMinutes(-1))))
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task an_event_with_a_notification_is_not_flagged()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page(Event("evt_1", Now.AddHours(-1))))
            .On("/notifications", HttpStatusCode.OK, Page(Notification("evt_1", "delivered", Now.AddHours(-1))));
        var check = Check(http);

        var report = await check.CheckAsync(Context, LogWith(Entry(Now.AddHours(-1), DeliveryOutcome.Accepted, "evt_1")));

        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task a_delivered_notification_with_no_matching_log_row_is_flagged()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page(Notification("evt_1", "delivered", Now.AddHours(-1))));
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        var flag = report.Flags.Should().ContainSingle().Subject;
        flag.Kind.Should().Be(ReconciliationFlagKind.DeliveredNotLogged);
        flag.EventId.Should().Be("evt_1");
    }

    [Fact]
    public async Task a_delivered_notification_just_now_is_not_flagged_yet()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page(Notification("evt_1", "delivered", Now.AddMinutes(-1))));
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task a_notification_that_was_never_delivered_is_not_treated_as_delivered_not_logged()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page(Notification("evt_1", "failed", null)));
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task a_rejected_log_entry_is_flagged_directly_with_no_paddle_match_needed()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var log = LogWith(new WebhookLogEntry(Guid.NewGuid().ToString("N"), "paddle", Now.AddMinutes(-30), DeliveryOutcome.Rejected)
        {
            Detail = "Signature mismatch.",
        });

        var report = await check.CheckAsync(Context, log);

        var flag = report.Flags.Should().ContainSingle().Subject;
        flag.Kind.Should().Be(ReconciliationFlagKind.Rejected);
        flag.Detail.Should().Be("Signature mismatch.");
    }

    [Fact]
    public async Task a_handler_failed_entry_names_which_handler_failed()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var log = LogWith(new WebhookLogEntry(Guid.NewGuid().ToString("N"), "paddle", Now.AddMinutes(-30), DeliveryOutcome.HandlerFailed)
        {
            EventId = "evt_1",
            Handlers = [new HandlerOutcome("LicenceHandler", false, "InvalidOperationException")],
        });

        var report = await check.CheckAsync(Context, log);

        var flag = report.Flags.Should().ContainSingle().Subject;
        flag.Kind.Should().Be(ReconciliationFlagKind.HandlerFailed);
        flag.Detail.Should().Contain("LicenceHandler");
    }

    [Fact]
    public async Task an_entry_that_failed_outside_the_handlers_says_how_in_its_flag()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        const string detail = "HttpRequestException was thrown while the delivery was read or dispatched, so the provider will deliver it again.";
        var log = LogWith(new WebhookLogEntry(Guid.NewGuid().ToString("N"), "paddle", Now.AddMinutes(-30), DeliveryOutcome.HandlerFailed)
        {
            Detail = detail,
        });

        var report = await check.CheckAsync(Context, log);

        report.Flags.Should().ContainSingle().Which.Detail.Should().Be(detail);
    }

    [Fact]
    public async Task a_flagged_entry_for_another_provider_is_left_out()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var log = LogWith(Entry(Now.AddMinutes(-30), DeliveryOutcome.Rejected, provider: "other"));

        var report = await check.CheckAsync(Context, log);

        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task flags_are_newest_first()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var log = LogWith(
            Entry(Now.AddHours(-3), DeliveryOutcome.Rejected),
            Entry(Now.AddHours(-1), DeliveryOutcome.Rejected));

        var report = await check.CheckAsync(Context, log);

        report.Flags.Select(f => f.At).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task the_window_covers_the_last_seven_days_ending_now()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.WindowStart.Should().Be(Now.AddDays(-7));
        report.WindowEnd.Should().Be(Now);
    }

    // ── Comparing only what was read ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task with_the_log_truncated_only_deliveries_since_the_oldest_entry_read_are_compared()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page(
                Notification("evt_before", "delivered", Now.AddDays(-3)),
                Notification("evt_after", "delivered", Now.AddHours(-2))));
        var check = Check(http);

        // A full log: every page full and another after it, the newest reaching back an hour a page.
        var log = new EndlessLog(page => Now.AddHours(-page - 0.5));

        var report = await check.CheckAsync(Context, log);

        // evt_before was delivered before the oldest entry read, so it may be in the log all the same.
        report.Flags.Should().ContainSingle().Which.EventId.Should().Be("evt_after");
        report.Findings.Should().ContainSingle(f => f.Title == "Log" && f.Status == SetupStatus.Warning);
    }

    [Fact]
    public async Task another_providers_deliveries_and_junk_cannot_truncate_paddles_read()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page(Notification("evt_1", "delivered", Now.AddDays(-2))));
        var check = Check(http);

        // Junk posted to a provider name that does not exist, newer than Paddle's one delivery and more
        // than a window read holds.
        var junk = Enumerable.Range(0, 4_500).Select(i => Entry(Now.AddSeconds(-i), DeliveryOutcome.UnknownProvider, provider: "anything"));
        var log = LogWith([.. junk, Entry(Now.AddDays(-2), DeliveryOutcome.Accepted, "evt_1")]);

        var report = await check.CheckAsync(Context, log);

        report.Flags.Should().BeEmpty();
        report.Findings.Should().NotContain(f => f.Status == SetupStatus.Warning);
    }

    [Fact]
    public async Task with_the_notifications_capped_only_events_since_the_oldest_one_read_are_checked()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page(
                Event("evt_recent", Now.AddHours(-3)),
                Event("evt_before_the_cut", Now.AddHours(-30))));

        // Newest first, an hour apart: the oldest read is ten hours back.
        OnCappedList(http, "/notifications", page => Notification($"evt_{page}", "failed", null, occurredAt: Now.AddHours(-page - 1)));
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        // evt_before_the_cut's notification could be past the cap; evt_recent's would have been read.
        report.Flags.Should().ContainSingle().Which.EventId.Should().Be("evt_recent");
        report.Findings.Should().ContainSingle(f => f.Title == "Paddle's notifications" && f.Status == SetupStatus.Warning);
    }

    [Fact]
    public async Task paddle_is_asked_for_its_lists_newest_first()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        await check.CheckAsync(Context, new InMemoryWebhookLog());

        http.Requests.Where(r => r.Path.StartsWith("/events", StringComparison.Ordinal) || r.Path.StartsWith("/notifications", StringComparison.Ordinal))
            .Should().HaveCount(2).And.OnlyContain(r => r.Path.Contains("order_by=id%5BDESC%5D"));
    }

    [Fact]
    public async Task with_the_events_capped_the_events_read_are_still_checked_and_it_says_so()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()));
        OnCappedList(http, "/events", page => Event($"evt_{page}", Now.AddHours(-page - 1)));
        http.On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Flags.Should().HaveCount(PaddleApiClient.MaxListPages).And.OnlyContain(f => f.Kind == ReconciliationFlagKind.EventNeverSent);
        report.Findings.Should().ContainSingle(f => f.Title == "Paddle's events" && f.Status == SetupStatus.Warning);
    }

    [Fact]
    public async Task nothing_outside_the_window_is_flagged_whatever_paddle_returns()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page(Event("evt_old", Now.AddDays(-9))))
            .On("/notifications", HttpStatusCode.OK, Page(Notification("evt_older", "delivered", Now.AddDays(-8))));
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task a_complete_read_has_no_warning()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, Page(Destination()))
            .On("/events", HttpStatusCode.OK, Page())
            .On("/notifications", HttpStatusCode.OK, Page());
        var check = Check(http);

        var report = await check.CheckAsync(Context, new InMemoryWebhookLog());

        report.Findings.Should().OnlyContain(f => f.Status == SetupStatus.Ok);
    }

    /// <summary>A log that always has another page: one Paddle entry per page, each older than the last.</summary>
    private sealed class EndlessLog(Func<int, DateTimeOffset> receivedAt) : IWebhookLogReader
    {
        public Task<DeliveryPage> ListAsync(DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default)
        {
            var page = cursor is null ? 0 : int.Parse(cursor);
            var entry = Entry(receivedAt(page), DeliveryOutcome.Accepted, $"evt_logged_{page}");
            return Task.FromResult(new DeliveryPage([entry], (page + 1).ToString()));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
