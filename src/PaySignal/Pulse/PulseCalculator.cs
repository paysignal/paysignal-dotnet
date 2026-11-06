using System.Text.Json;
using PaySignal.Log;

namespace PaySignal.Pulse;

/// <summary>
/// Builds the Pulse report from the delivery log: counts per day by outcome and signal, the time since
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

        var lagSeconds = entries
            .Where(e => e.OccurredAt is not null)
            .Select(e => (e.ReceivedAt - e.OccurredAt!.Value).TotalSeconds)
            .Where(seconds => seconds >= 0)
            .ToList();
        var lag = lagSeconds.Count > 0 ? new PulseLag(lagSeconds.Count, lagSeconds.Average(), lagSeconds.Max()) : null;

        return new PulseReport(lastDeliveryAt, WindowDays, days, lag, truncated);
    }
}
