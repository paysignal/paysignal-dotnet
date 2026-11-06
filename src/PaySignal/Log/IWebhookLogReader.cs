namespace PaySignal.Log;

/// <summary>What the admin area reads the delivery log through.</summary>
public interface IWebhookLogReader
{
    /// <summary>
    /// One page of the entries the filter selects, newest first. A store answers every
    /// <see cref="DeliveryFilterKind"/>: Reconciliation reads one provider's deliveries with
    /// <see cref="DeliveryFilter.ByProvider"/>, and an id filter names its provider in
    /// <see cref="DeliveryFilter.Provider"/>. A store that keeps entries in a list can answer with
    /// <see cref="DeliveryFilter.Matches"/>.
    /// </summary>
    /// <param name="filter">Which deliveries; <see cref="DeliveryFilter.All"/> for every one.</param>
    /// <param name="cursor">A previous page's <see cref="DeliveryPage.NextCursor"/>, or null for the first page.</param>
    /// <param name="pageSize">How many entries a page holds at most.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="FormatException">The cursor is not one this store handed out.</exception>
    Task<DeliveryPage> ListAsync(
        DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default);
}
