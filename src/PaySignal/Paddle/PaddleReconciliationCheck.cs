using System.Text.Json;
using Microsoft.Extensions.Options;
using PaySignal.Log;
using PaySignal.Reconciliation;
using PaySignal.Setup;

namespace PaySignal.Paddle;

/// <summary>
/// Reconciles Paddle's account against this app's delivery log over a recent window: events Paddle
/// recorded, what it says it sent this app's destination, and what actually arrived. Two reads,
/// <c>GET /events</c> and <c>GET /notifications</c>; nothing at Paddle changes.
/// </summary>
internal sealed class PaddleReconciliationCheck : IProviderReconciliationCheck
{
    internal const string EventsPermission = "notification.read";
    internal const string NotificationsPermission = "notification.read";

    // Paddle retains both for 90 days; a week is enough to catch a stuck destination without a call this
    // big becoming the norm on every page load.
    internal static readonly TimeSpan Window = TimeSpan.FromDays(7);

    // An event that happened moments ago may not have a notification yet, and a notification Paddle just
    // marked delivered may not have reached this app's log yet: both are normal, not a mismatch.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    private readonly PaddleOptions _options;
    private readonly PaddleApiClient _api;
    private readonly TimeProvider _time;

    public PaddleReconciliationCheck(IHttpClientFactory httpClientFactory, IOptions<PaddleOptions> options, TimeProvider time)
    {
        _options = options.Value;
        _api = new PaddleApiClient(httpClientFactory, options);
        _time = time;
    }

    public string Provider => PaddleEvents.ProviderName;

    public async Task<ReconciliationReport> CheckAsync(
        SetupCheckContext context, IWebhookLogReader log, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(log);

        var now = _time.GetUtcNow();
        var windowStart = now - Window;
        var findings = new List<SetupFinding>();

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            findings.Add(new SetupFinding("Paddle", SetupStatus.Problem, "ApiKey is not set, so nothing can be reconciled."));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }

        IReadOnlyList<JsonElement> settings;
        try
        {
            settings = await _api.ListAsync("/notification-settings", "list the notification destinations", PaddleSetupCheck.ListPermission, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PaySignalException exception)
        {
            findings.Add(new SetupFinding("Paddle", SetupStatus.Problem, exception.Message));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }
        catch (HttpRequestException exception)
        {
            findings.Add(new SetupFinding("Paddle", SetupStatus.Problem, $"Could not reach Paddle: {exception.Message}"));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            findings.Add(new SetupFinding("Paddle", SetupStatus.Problem, "Paddle did not answer in time. Try again shortly."));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }

        var mine = settings
            .Where(d => d.TextOf("type") == "url" && PaddleDestinationMatch.PointsAt(d, context.WebhookPath) && PaddleDestinationMatch.SignsWith(d, _options.WebhookSecret))
            .ToList();

        if (mine.Count != 1)
        {
            findings.Add(new SetupFinding(
                "This app's destination", SetupStatus.Problem,
                mine.Count == 0
                    ? "No destination signs with this app's WebhookSecret, so reconciliation cannot tell which one is this app's. Fix Setup first."
                    : $"{mine.Count} destinations sign with this app's WebhookSecret; reconciliation needs exactly one. Fix Setup first."));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }

        var destination = mine[0];
        var destinationId = destination.TextOf("id") ?? string.Empty;

        IReadOnlyList<JsonElement> events;
        IReadOnlyList<JsonElement> notifications;
        try
        {
            events = await _api.ListAsync(
                "/events", "list events", EventsPermission, cancellationToken,
                new Dictionary<string, string>
                {
                    ["event_type"] = string.Join(',', PaddleEvents.MappedEvents),
                    ["from"] = windowStart.ToString("O"),
                    ["to"] = now.ToString("O"),
                }).ConfigureAwait(false);

            notifications = await _api.ListAsync(
                "/notifications", "list the notifications sent to this app's destination", NotificationsPermission, cancellationToken,
                new Dictionary<string, string>
                {
                    ["notification_setting_id"] = destinationId,
                    ["from"] = windowStart.ToString("O"),
                    ["to"] = now.ToString("O"),
                }).ConfigureAwait(false);
        }
        catch (PaySignalException exception)
        {
            findings.Add(new SetupFinding("Paddle", SetupStatus.Problem, exception.Message));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }
        catch (HttpRequestException exception)
        {
            findings.Add(new SetupFinding("Paddle", SetupStatus.Problem, $"Could not reach Paddle: {exception.Message}"));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            findings.Add(new SetupFinding("Paddle", SetupStatus.Problem, "Paddle did not answer in time. Try again shortly."));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }

        // Paddle's own deliveries only, read under their own key: another provider's volume, or junk posted
        // to a provider name that does not exist, cannot use up the pages this reads.
        var (logEntries, _, truncated) = await LogWindow.ReadAsync(log, DeliveryFilter.ByProvider(Provider), windowStart, cancellationToken)
            .ConfigureAwait(false);

        var flags = Flags(events, notifications, logEntries, now).OrderByDescending(f => f.At).ToList();

        findings.Add(new SetupFinding(
            "This app's destination", SetupStatus.Ok,
            $"Checked the last {Window.Days} days against “{destination.TextOf("description") ?? "(unnamed)"}”."));
        if (truncated)
        {
            findings.Add(new SetupFinding(
                "Log", SetupStatus.Warning,
                "The log held more entries than this check reads in one pass; deliveries earlier in the window were not compared."));
        }

        return new ReconciliationReport(Provider, windowStart, now, findings, flags);
    }

    private IEnumerable<ReconciliationFlag> Flags(
        IReadOnlyList<JsonElement> events, IReadOnlyList<JsonElement> notifications, IReadOnlyList<WebhookLogEntry> logEntries, DateTimeOffset now)
    {
        var cutoff = now - Grace;

        var notifiedEventIds = notifications
            .Select(n => n.ObjectOf("payload")?.TextOf("event_id"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        foreach (var e in events)
        {
            var occurredAt = e.TimeOf("occurred_at");
            var eventId = e.TextOf("event_id");
            if (occurredAt is null || occurredAt > cutoff || eventId is null || notifiedEventIds.Contains(eventId))
                continue;

            yield return new ReconciliationFlag(
                ReconciliationFlagKind.EventNeverSent, occurredAt.Value, eventId, e.TextOf("event_type"),
                "This event happened at Paddle, but no notification for it was ever sent to this app's destination — it is probably not subscribed to this event type.");
        }

        var loggedEventIds = logEntries.Where(e => e.EventId is not null).Select(e => e.EventId!).ToHashSet(StringComparer.Ordinal);

        foreach (var n in notifications)
        {
            if (n.TextOf("status") != "delivered")
                continue;

            var deliveredAt = n.TimeOf("delivered_at");
            var payload = n.ObjectOf("payload");
            var eventId = payload?.TextOf("event_id");
            if (deliveredAt is null || deliveredAt > cutoff || eventId is null || loggedEventIds.Contains(eventId))
                continue;

            yield return new ReconciliationFlag(
                ReconciliationFlagKind.DeliveredNotLogged, deliveredAt.Value, eventId, payload?.TextOf("event_type") ?? n.TextOf("type"),
                "Paddle marked this delivered, but no attempt for it is in this app's log. Check that the destination really points here, and that the app was reachable at the time.");
        }

        foreach (var entry in logEntries)
        {
            if (entry.Outcome == DeliveryOutcome.Rejected)
            {
                yield return new ReconciliationFlag(
                    ReconciliationFlagKind.Rejected, entry.ReceivedAt, null, null,
                    entry.Detail ?? "Rejected.");
            }
            else if (entry.Outcome == DeliveryOutcome.HandlerFailed)
            {
                // With no handler named, the delivery failed outside them, and the entry's detail says how.
                var failed = string.Join(", ", entry.Handlers.Where(h => !h.Succeeded).Select(h => h.Handler));
                yield return new ReconciliationFlag(
                    ReconciliationFlagKind.HandlerFailed, entry.ReceivedAt, entry.EventId, entry.EventType,
                    string.IsNullOrEmpty(failed) ? entry.Detail ?? "A handler failed." : $"{failed} failed, so Paddle was asked to redeliver.");
            }
        }
    }
}
