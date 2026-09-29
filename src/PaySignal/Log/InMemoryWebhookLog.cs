using System.Globalization;

namespace PaySignal.Log;

/// <summary>
/// The delivery log in the process's memory, for tests and for trying the admin area out. Lost on every
/// restart and not shared between instances, so a deployed app uses a real store. Keeps the newest
/// <see cref="Capacity"/> entries.
/// </summary>
internal sealed class InMemoryWebhookLog : IWebhookLog, IWebhookLogReader
{
    internal const int Capacity = 10_000;

    // Sorts as a plain string in arrival order; the id breaks ties between deliveries in the same tick.
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    private readonly List<WebhookLogEntry> _entries = [];

    public Task WriteAsync(WebhookLogEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        lock (_entries)
        {
            _entries.Add(entry);
            if (_entries.Count > Capacity)
                _entries.Remove(_entries.MinBy(SortKeyOf)!);
        }

        return Task.CompletedTask;
    }

    public Task<DeliveryPage> ListAsync(
        DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        if (cursor is not null)
            CheckCursor(cursor);

        List<WebhookLogEntry> matching;
        lock (_entries)
        {
            matching = _entries
                .Where(filter.Matches)
                .Where(entry => cursor is null || string.CompareOrdinal(SortKeyOf(entry), cursor) < 0)
                .OrderByDescending(SortKeyOf, StringComparer.Ordinal)
                .Take(pageSize + 1)
                .ToList();
        }

        // One more than a page was asked for, so a full last page does not offer an empty one after it.
        var entries = matching.Take(pageSize).ToList();
        var next = matching.Count > pageSize ? SortKeyOf(entries[^1]) : null;
        return Task.FromResult(new DeliveryPage(entries, next));
    }

    private static string SortKeyOf(WebhookLogEntry entry) =>
        $"{entry.ReceivedAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}#{entry.Id}";

    private static void CheckCursor(string cursor)
    {
        var hash = cursor.IndexOf('#');
        if (hash < 0 || !DateTime.TryParseExact(cursor[..hash], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new FormatException("The cursor is not one this delivery log handed out.");
    }
}
