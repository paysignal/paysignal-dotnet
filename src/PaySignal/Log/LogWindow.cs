namespace PaySignal.Log;

/// <summary>
/// Reads the delivery log's newest entries back to a cutoff, for a feature that looks at a recent window
/// rather than one page: Pulse (all providers) and a provider's Reconciliation check (its own). Shared so
/// both stop paging the same way and agree on what "truncated" means.
/// </summary>
internal static class LogWindow
{
    // Generous for a payment webhook's normal volume; a log that needs more than this in one window is
    // shown as truncated rather than read in full, the same trade Paddle's own list calls make.
    private const int PageSize = 200;
    private const int MaxPages = 20;

    /// <param name="reader">The log to read.</param>
    /// <param name="cutoff">Entries at or after this are kept; older ones stop the read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// Every entry at or after <paramref name="cutoff"/>, newest first; the newest entry overall even when
    /// it predates the cutoff (so "last delivery" is not limited to the window); and whether the cap was
    /// reached before the cutoff or the log's end, meaning the window is incomplete.
    /// </returns>
    public static async Task<(IReadOnlyList<WebhookLogEntry> Entries, WebhookLogEntry? Newest, bool Truncated)> ReadAsync(
        IWebhookLogReader reader, DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        var entries = new List<WebhookLogEntry>();
        WebhookLogEntry? newest = null;
        string? cursor = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var result = await reader.ListAsync(DeliveryFilter.All, cursor, PageSize, cancellationToken).ConfigureAwait(false);
            if (page == 0 && result.Entries.Count > 0)
                newest = result.Entries[0];

            var reachedCutoff = false;
            foreach (var entry in result.Entries)
            {
                if (entry.ReceivedAt < cutoff)
                {
                    reachedCutoff = true;
                    break;
                }

                entries.Add(entry);
            }

            if (reachedCutoff || result.NextCursor is null)
                return (entries, newest, false);

            cursor = result.NextCursor;
        }

        return (entries, newest, true);
    }
}
