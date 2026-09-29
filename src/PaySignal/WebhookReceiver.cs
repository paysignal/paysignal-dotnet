using Microsoft.Extensions.Logging;
using PaySignal.Log;

namespace PaySignal;

internal sealed class WebhookReceiver(
    ProviderResolver resolver,
    ISignalDispatcher dispatcher,
    WebhookDelivery delivery,
    TimeProvider timeProvider,
    ILogger<WebhookReceiver> logger,
    IWebhookLog? log = null)
    : IWebhookReceiver
{
    // The provider segment comes from the URL, so for an unknown provider it is whatever the caller sent.
    private const int MaxUnknownProviderLength = 64;

    public async Task<WebhookStatus> ReceiveAsync(
        string provider, WebhookRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (status, entry) = await ReceiveAndDispatchAsync(provider, request, cancellationToken).ConfigureAwait(false);

        // After the handlers, so the entry carries their outcomes and the links they made.
        if (log is not null)
            await WriteLogAsync(log, entry).ConfigureAwait(false);

        return status;
    }

    private async Task<(WebhookStatus Status, WebhookLogEntry Entry)> ReceiveAndDispatchAsync(
        string provider, WebhookRequest request, CancellationToken cancellationToken)
    {
        var receivedAt = timeProvider.GetUtcNow();
        var entry = new WebhookLogEntry(Guid.NewGuid().ToString("N"), provider, receivedAt, DeliveryOutcome.UnknownProvider);

        var paymentProvider = resolver.Find(provider);
        if (paymentProvider is null)
        {
            logger.LogWarning("Webhook addressed to {Provider}, which is not a registered provider.", provider);
            return (WebhookStatus.UnknownProvider, entry with
            {
                Provider = provider.Length > MaxUnknownProviderLength ? provider[..MaxUnknownProviderLength] : provider,
            });
        }

        entry = entry with { Provider = paymentProvider.Name };

        var outcome = await paymentProvider
            .ReadWebhookAsync(request, receivedAt, cancellationToken)
            .ConfigureAwait(false);

        if (outcome.IsRejected)
        {
            // Otherwise silent on this side: the provider logs the refusal in its own delivery
            // list, and the only symptom here is purchases quietly not arriving. The detail names
            // which cause it was, and never carries the signature or the body.
            logger.LogWarning(
                "Rejected {Provider} webhook ({Reason}): {Detail}",
                paymentProvider.Name, outcome.Rejection, outcome.Detail);
            return (WebhookStatus.Rejected, entry with
            {
                Outcome = DeliveryOutcome.Rejected,
                Rejection = outcome.Rejection,
                Detail = outcome.Detail,
            });
        }

        entry = entry with
        {
            EventId = outcome.EventId ?? outcome.Signal?.EventId,
            EventType = outcome.EventType,
            OccurredAt = outcome.OccurredAt ?? outcome.Signal?.OccurredAt,
        };

        if (outcome.Signal is null)
        {
            // Acknowledged, and nothing else happens. This line is the only trace of it, and without it
            // a purchase that the app never hears about looks the same as one that was never sent.
            var reason = outcome.Detail ?? "the event is not one this provider maps.";
            logger.LogInformation(
                "{Provider} webhook accepted, no signal raised: {Detail}",
                paymentProvider.Name, reason);
            return (WebhookStatus.Accepted, entry with { Outcome = DeliveryOutcome.Ignored, Detail = reason });
        }

        var dispatched = await dispatcher.DispatchAsync(outcome.Signal, cancellationToken).ConfigureAwait(false);
        return (dispatched.Succeeded ? WebhookStatus.Accepted : WebhookStatus.HandlerFailed, entry with
        {
            Outcome = dispatched.Succeeded ? DeliveryOutcome.Accepted : DeliveryOutcome.HandlerFailed,
            Signal = outcome.Signal.GetType().Name,
            Refs = outcome.Signal.Refs,
            Handlers = dispatched.Handlers,
            Links = delivery.Links,
        });
    }

    private async Task WriteLogAsync(IWebhookLog webhookLog, WebhookLogEntry entry)
    {
        try
        {
            // Not the request's token: the delivery happened, and its handlers ran, whether or not the
            // provider is still waiting for the answer.
            await webhookLog.WriteAsync(entry, CancellationToken.None).ConfigureAwait(false);
        }
        // Any failure, deliberately: the log records deliveries and is no part of receiving one. A failed
        // write must not turn a delivery the handlers already applied into a failure the provider redelivers.
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Could not write the {Provider} delivery of {EventId} to the delivery log. The webhook's answer is unchanged.",
                entry.Provider, entry.EventId);
        }
    }
}
