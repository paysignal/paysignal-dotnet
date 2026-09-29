namespace PaySignal.Log;

/// <summary>What the admin area reads the delivery log through.</summary>
public interface IWebhookLogReader
{
    /// <summary>One page of the entries the filter selects, newest first.</summary>
    /// <param name="filter">Which deliveries; <see cref="DeliveryFilter.All"/> for every one.</param>
    /// <param name="cursor">A previous page's <see cref="DeliveryPage.NextCursor"/>, or null for the first page.</param>
    /// <param name="pageSize">How many entries a page holds at most.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="FormatException">The cursor is not one this store handed out.</exception>
    Task<DeliveryPage> ListAsync(
        DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default);
}
