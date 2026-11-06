using System.Text.Json;
using PaySignal.Log;

namespace PaySignal.Pulse;

/// <summary>
/// Builds the Pulse report from the delivery log: counts per UTC day by outcome and signal, the time since
/// the last delivery, and arrival lag. Reads only; nothing is stored.
/// </summary>
internal static class PulseCalculator
{
    public const int WindowDays = 14;

    private static readonly JsonNamingPolicy OutcomeNaming = JsonNamingPolicy.KebabCaseLower;

    /// <summary>Reads the log's last <see cref="WindowDays"/> and builds the report.</summary>
    public static async Task<PulseReport> ComputeAsync(
        IWebhookLogReader reader, TimeProvider time, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var (entries, newest, truncated) = await LogWindow.ReadAsync(reader, DeliveryFilter.All, now.AddDays(-WindowDays), cancellationToken).ConfigureAwait(false);
        return Compute(entries, now, newest?.ReceivedAt, truncated);
    }

    internal static PulseReport Compute(
        IReadOnlyList<WebhookLogEntry> entries, DateTimeOffset now, DateTimeOffset? lastDeliveryAt, bool truncated)
    {
        var byDay = entries.ToLookup(e => DateOnly.FromDateTime(e.ReceivedAt.UtcDateTime));

        var days = new List<PulseDay>();
        for (var offset = WindowDays - 1; offset >= 0; offset--)
        {
            var date = DateOnly.FromDateTime(now.UtcDateTime.Date).AddDays(-offset);
            var dayEntries = byDay[date].ToList();

            days.Add(new PulseDay(
                date,
                dayEntries.Count,
                dayEntries.GroupBy(e => OutcomeNaming.ConvertName(e.Outcome.ToString())).ToDictionary(g => g.Key, g => g.Count()),
                dayEntries.Where(e => e.Signal is not null).GroupBy(e => e.Signal!).ToDictionary(g => g.Key, g => g.Count())));
        }

        return new PulseReport(lastDeliveryAt, WindowDays, days, LagOf(entries), truncated);
    }

    /// <summary>
    /// Lag over each event's first attempt in the window. A retry after a handler failed, or a replay from the
    /// provider's dashboard, arrives hours after the event happened; counted, it would read as hours of
    /// delivery lag that never happened. The window is all the log is read for, so a replay of an event whose
    /// first attempt is older than the window still counts, from the replay.
    /// </summary>
    private static PulseLag? LagOf(IReadOnlyList<WebhookLogEntry> entries)
    {
        var lagSeconds = entries
            .Where(e => e.OccurredAt is not null)
            .GroupBy(e => (e.Provider, Event: e.EventId ?? e.Id))
            .Select(attempts => attempts.OrderBy(e => e.ReceivedAt).First())
            .Select(first => (first.ReceivedAt - first.OccurredAt!.Value).TotalSeconds)   // Only entries with one were kept.
            .Where(seconds => seconds >= 0)
            .Order()
            .ToList();

        return lagSeconds.Count == 0
            ? null
            : new PulseLag(lagSeconds.Count, Percentile(lagSeconds, 0.5), Percentile(lagSeconds, 0.95));
    }

    /// <summary>The value below which <paramref name="fraction"/> of the sorted values fall, interpolated between neighbours.</summary>
    internal static double Percentile(IReadOnlyList<double> sorted, double fraction)
    {
        var rank = fraction * (sorted.Count - 1);
        var below = (int)Math.Floor(rank);
        var above = Math.Min(below + 1, sorted.Count - 1);
        return sorted[below] + ((rank - below) * (sorted[above] - sorted[below]));
    }
}
