using Microsoft.Extensions.Logging;

namespace PaySignal;

internal sealed class WebhookReceiver(
    ProviderResolver resolver,
    ISignalDispatcher dispatcher,
    TimeProvider timeProvider,
    ILogger<WebhookReceiver> logger)
    : IWebhookReceiver
{
    public async Task<WebhookStatus> ReceiveAsync(
        string provider, WebhookRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var paymentProvider = resolver.Find(provider);
        if (paymentProvider is null)
        {
            logger.LogWarning("Webhook addressed to {Provider}, which is not a registered provider.", provider);
            return WebhookStatus.UnknownProvider;
        }

        var outcome = await paymentProvider
            .ReadWebhookAsync(request, timeProvider.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (outcome.IsRejected)
        {
            // Otherwise silent on this side: the provider logs the refusal in its own delivery
            // list, and the only symptom here is purchases quietly not arriving. The detail names
            // which cause it was, and never carries the signature or the body.
            logger.LogWarning(
                "Rejected {Provider} webhook ({Reason}): {Detail}",
                paymentProvider.Name, outcome.Rejection, outcome.Detail);
            return WebhookStatus.Rejected;
        }

        if (outcome.Signal is null)
        {
            // Acknowledged, and nothing else happens. This line is the only trace of it, and without it
            // a purchase that the app never hears about looks the same as one that was never sent.
            logger.LogInformation(
                "{Provider} webhook accepted, no signal raised: {Detail}",
                paymentProvider.Name, outcome.Detail ?? "the event is not one this provider maps.");
            return WebhookStatus.Accepted;
        }

        var dispatched = await dispatcher.DispatchAsync(outcome.Signal, cancellationToken).ConfigureAwait(false);
        return dispatched.Succeeded ? WebhookStatus.Accepted : WebhookStatus.HandlerFailed;
    }
}
