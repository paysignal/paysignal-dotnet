using System.Text.Json;
using Microsoft.Extensions.Options;
using PaySignal.Log;
using PaySignal.Reconciliation;
using PaySignal.Setup;

namespace PaySignal.Stripe;

/// <summary>
/// Reconciles Stripe's account against this app's delivery log over a recent window: the events PaySignal maps that
/// Stripe made, and which of them reached the log. Three reads — the webhook endpoints, the events, and the events
/// Stripe failed to deliver — and nothing at Stripe changes.
/// </summary>
/// <remarks>
/// Stripe keeps no per-endpoint record of deliveries that its API can read: only whether an event failed to reach some
/// endpoint on the account (<c>delivery_success=false</c>). So an event missing from the log is flagged as never having
/// reached this app, with words that say whether Stripe reports a failed delivery for it, not which endpoint failed.
/// </remarks>
internal sealed class StripeReconciliationCheck : IProviderReconciliationCheck
{
    internal const string EventsPermission = "Events: Read";

    // Stripe keeps events for 30 days; a week is enough to catch a stuck endpoint without a call this big becoming the
    // norm on every page load.
    internal static readonly TimeSpan Window = TimeSpan.FromDays(7);

    // An event made moments ago may not have been delivered yet, or not reached the log yet: normal, not a mismatch.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    private readonly StripeOptions _options;
    private readonly StripeApiClient _api;
    private readonly TimeProvider _time;

    public StripeReconciliationCheck(IHttpClientFactory httpClientFactory, IOptions<StripeOptions> options, TimeProvider time)
    {
        _options = options.Value;
        _api = new StripeApiClient(httpClientFactory, options);
        _time = time;
    }

    public string Provider => StripeEvents.ProviderName;

    public async Task<ReconciliationReport> CheckAsync(
        SetupCheckContext context, IWebhookLogReader log, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(log);

        var now = _time.GetUtcNow();
        var windowStart = now - Window;
        var findings = new List<SetupFinding>();

        if (string.IsNullOrWhiteSpace(_options.SecretKey))
        {
            findings.Add(new SetupFinding("Stripe", SetupStatus.Problem, "SecretKey is not set, so nothing can be reconciled."));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }

        IReadOnlyList<JsonElement> mine;
        StripeList events;
        StripeList failed;
        try
        {
            mine = (await StripeEndpoints.ListAsync(_api, cancellationToken).ConfigureAwait(false))
                .Where(endpoint => StripeEndpoints.PointsAt(endpoint, context.WebhookPath))
                .ToList();

            if (mine.Count == 0)
            {
                findings.Add(new SetupFinding(
                    "This app's endpoint", SetupStatus.Problem,
                    $"No webhook endpoint points at {context.WebhookPath}, so Stripe sends this app nothing. Fix Setup first."));
                return new ReconciliationReport(Provider, windowStart, now, findings, []);
            }

            events = await ListEventsAsync(windowStart, deliveryFailed: false, cancellationToken).ConfigureAwait(false);
            failed = await ListEventsAsync(windowStart, deliveryFailed: true, cancellationToken).ConfigureAwait(false);
        }
        catch (PaySignalException exception)
        {
            findings.Add(new SetupFinding("Stripe", SetupStatus.Problem, exception.Message));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }
        catch (HttpRequestException exception)
        {
            findings.Add(new SetupFinding("Stripe", SetupStatus.Problem, $"Could not reach Stripe: {exception.Message}"));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            findings.Add(new SetupFinding("Stripe", SetupStatus.Problem, "Stripe did not answer in time. Try again shortly."));
            return new ReconciliationReport(Provider, windowStart, now, findings, []);
        }

        // Stripe's own deliveries only, read under their own key: another provider's volume can't use up its pages.
        var (logEntries, _, logTruncated) = await LogWindow.ReadAsync(log, DeliveryFilter.ByProvider(Provider), windowStart, cancellationToken)
            .ConfigureAwait(false);

        // A truncated log was read back only to its oldest entry returned, so an event before that may be in the log
        // all the same. Stripe's list is newest first, so a capped one lacks only its oldest events.
        var from = (logTruncated && logEntries.Count > 0 ? logEntries[^1].ReceivedAt : windowStart) + Grace;
        var flags = Flags(events.Items, failed.Items, logEntries, from, now - Grace).OrderByDescending(flag => flag.At).ToList();

        findings.Add(new SetupFinding(
            "This app's endpoint", SetupStatus.Ok,
            mine.Count == 1
                ? $"Checked the last {Window.Days} days against “{mine[0].TextOf("description") ?? mine[0].TextOf("url")}”. "
                    + "Stripe reports a failed delivery for the account, not for an endpoint."
                : $"Checked the last {Window.Days} days. {mine.Count} endpoints point here, and Stripe reports a failed delivery "
                    + "for the account, not for one of them."));
        findings.AddRange(Incomplete(events.Truncated || failed.Truncated, logTruncated));

        return new ReconciliationReport(Provider, windowStart, now, findings, flags);
    }

    // The mapped events since the start of the window, newest first: all of them, or those Stripe failed to deliver to
    // some endpoint on the account.
    private Task<StripeList> ListEventsAsync(DateTimeOffset since, bool deliveryFailed, CancellationToken cancellationToken)
    {
        var query = StripeEvents.MappedEvents.Select(name => new KeyValuePair<string, string>("types[]", name)).ToList();
        query.Add(new("created[gte]", since.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (deliveryFailed)
            query.Add(new("delivery_success", "false"));

        return _api.ListAsync(
            "/v1/events",
            query,
            deliveryFailed ? "list the events Stripe failed to deliver" : "list events",
            EventsPermission,
            cancellationToken);
    }

    /// <summary>
    /// A warning for each list that was cut short, saying what could not be compared because of it. The page shows the
    /// report as incomplete while any is there.
    /// </summary>
    private static IEnumerable<SetupFinding> Incomplete(bool events, bool log)
    {
        const int cap = StripeApiClient.MaxListPages * StripeApiClient.ListPageSize;

        if (events)
        {
            yield return new SetupFinding(
                "Stripe's events", SetupStatus.Warning,
                $"Stripe had more than {cap} events in the window, more than this check reads, so only the newest {cap} were compared with the log.");
        }

        if (log)
        {
            yield return new SetupFinding(
                "Log", SetupStatus.Warning,
                "The log held more of Stripe's deliveries in the window than this check reads in one pass, "
                + "so only events since the oldest of those it read were compared with it.");
        }
    }

    private static IEnumerable<ReconciliationFlag> Flags(
        IReadOnlyList<JsonElement> events, IReadOnlyList<JsonElement> failed, IReadOnlyList<WebhookLogEntry> logEntries,
        DateTimeOffset from, DateTimeOffset cutoff)
    {
        var loggedEventIds = logEntries.Where(e => e.EventId is not null).Select(e => e.EventId!).ToHashSet(StringComparer.Ordinal);
        var failedEventIds = failed.Select(e => e.TextOf("id")).OfType<string>().ToHashSet(StringComparer.Ordinal);

        foreach (var e in events)
        {
            var createdAt = e.TimeOf("created");
            var eventId = e.TextOf("id");
            if (createdAt is null || createdAt < from || createdAt > cutoff || eventId is null || loggedEventIds.Contains(eventId))
                continue;

            // Still pending for some endpoint counts as a failed delivery too: Stripe is retrying it.
            var failedDelivery = failedEventIds.Contains(eventId) || PendingWebhooks(e) > 0;
            yield return new ReconciliationFlag(
                ReconciliationFlagKind.EventNeverSent, createdAt.Value, eventId, e.TextOf("type"),
                failedDelivery
                    ? "Stripe reports a failed delivery of this event, and no attempt for it is in this app's log. Check that the endpoint "
                      + "really points here, and that the app was reachable at the time. Stripe retries it for up to three days."
                    : "No attempt for this event is in this app's log, and Stripe reports no failed delivery of it: the endpoint that points "
                      + "here is probably not subscribed to this event type, or the event went to another endpoint.");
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
                var failedHandlers = string.Join(", ", entry.Handlers.Where(h => !h.Succeeded).Select(h => h.Handler));
                yield return new ReconciliationFlag(
                    ReconciliationFlagKind.HandlerFailed, entry.ReceivedAt, entry.EventId, entry.EventType,
                    string.IsNullOrEmpty(failedHandlers) ? entry.Detail ?? "A handler failed." : $"{failedHandlers} failed, so Stripe was asked to redeliver.");
            }
        }
    }

    private static long PendingWebhooks(JsonElement e) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty("pending_webhooks", out var pending) && pending.TryGetInt64(out var count)
            ? count
            : 0;
}
