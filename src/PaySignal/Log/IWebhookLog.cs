namespace PaySignal.Log;

/// <summary>
/// Where the delivery log is written: one entry per webhook delivery attempt, after its handlers ran. The
/// write path alone, so a store an app writes itself keeps compiling when the admin area gains views; the
/// reading side is <see cref="IWebhookLogReader"/>.
/// </summary>
public interface IWebhookLog
{
    /// <summary>
    /// Adds an entry. A failure is logged by the caller and never changes the webhook's answer, so a store
    /// may simply throw.
    /// </summary>
    /// <param name="entry">The delivery to record.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task WriteAsync(WebhookLogEntry entry, CancellationToken cancellationToken = default);
}
