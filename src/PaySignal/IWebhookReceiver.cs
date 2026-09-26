namespace PaySignal;

/// <summary>
/// Takes a webhook from the host and carries it through verification and dispatch. The
/// ready-made route calls it; an app whose webhook URL is already registered at the provider
/// calls it from a route of its own instead.
/// </summary>
public interface IWebhookReceiver
{
    /// <summary>Verifies a webhook with the named provider and delivers the signal it maps to.</summary>
    /// <param name="provider">The provider's name, from the route.</param>
    /// <param name="request">The delivery as received, with the body untouched.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>How it went, for the host to turn into a response.</returns>
    Task<WebhookStatus> ReceiveAsync(
        string provider, WebhookRequest request, CancellationToken cancellationToken = default);
}
