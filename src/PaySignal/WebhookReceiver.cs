using System.Runtime.ExceptionServices;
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

    // The log is written before the answer, not after it: a host that freezes once the response is sent,
    // such as AWS Lambda, would lose a write still running. So a slow store is given up on instead, well
    // inside the time the provider waits for the answer, rather than holding it until the provider redelivers.
    internal static readonly TimeSpan LogWriteTimeout = TimeSpan.FromSeconds(2);

    public async Task<WebhookStatus> ReceiveAsync(
        string provider, WebhookRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);

        var (status, entry) = await ReceiveAndDispatchAsync(provider, request, cancellationToken).ConfigureAwait(false);

        // After the handlers, so the entry carries their outcomes and the links they made.
        await WriteLogAsync(entry).ConfigureAwait(false);

        return status;
    }

    private async Task<(WebhookStatus Status, WebhookLogEntry Entry)> ReceiveAndDispatchAsync(
        string provider, WebhookRequest request, CancellationToken cancellationToken)
    {
        var receivedAt = timeProvider.GetUtcNow();
        var entry = new WebhookLogEntry(
            Guid.NewGuid().ToString("N"),
            provider.Length > MaxUnknownProviderLength ? provider[..MaxUnknownProviderLength] : provider,
            receivedAt,
            DeliveryOutcome.UnknownProvider);

        // The entry is filled in as the delivery gets further, so a failure below still logs how far it got.
        try
        {
            var paymentProvider = resolver.Find(provider);
            if (paymentProvider is null)
            {
                logger.LogWarning("Webhook addressed to {Provider}, which is not a registered provider.", provider);
                return (WebhookStatus.UnknownProvider, entry);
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

            // Thrown here rather than by the provider, so the entry and the line below name the event.
            if (outcome.Failure is { } failure)
                ExceptionDispatchInfo.Throw(failure);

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

            entry = entry with { Signal = outcome.Signal.GetType().Name, Refs = outcome.Signal.Refs };

            var dispatched = await dispatcher.DispatchAsync(outcome.Signal, cancellationToken).ConfigureAwait(false);
            return (dispatched.Succeeded ? WebhookStatus.Accepted : WebhookStatus.HandlerFailed, entry with
            {
                Outcome = dispatched.Succeeded ? DeliveryOutcome.Accepted : DeliveryOutcome.HandlerFailed,
                Handlers = dispatched.Handlers,
                Links = delivery.Links,
            });
        }
        // Anything that escapes: a provider whose read throws or failed, an app's own dispatcher, or the
        // request cancelled while the event was read or the handlers ran. The exception goes on to the host,
        // which answers 500, and the provider delivers the event again. Without the entry and the line, the
        // attempt would leave no trace on this side, and the log exists for exactly that.
        catch (Exception exception)
        {
            var failed = Failed(entry, exception, cancellationToken);
            LogFailure(failed, exception, cancellationToken);
            await WriteLogAsync(failed).ConfigureAwait(false);
            throw;
        }
    }

    private WebhookLogEntry Failed(WebhookLogEntry entry, Exception exception, CancellationToken cancellationToken) =>
        entry with
        {
            Outcome = DeliveryOutcome.HandlerFailed,

            // The exception's type, never its message, as for a handler: the message can carry anything.
            Detail = IsCancelledRequest(exception, cancellationToken)
                ? "The request was cancelled before the delivery finished, so the provider will deliver it again."
                : $"{exception.GetType().Name} was thrown while the delivery was read or dispatched, so the provider will deliver it again.",
            Links = delivery.Links,
        };

    private void LogFailure(WebhookLogEntry failed, Exception exception, CancellationToken cancellationToken)
    {
        // A provider that hangs up mid-delivery delivers again, so there is nothing for the app to do.
        var level = IsCancelledRequest(exception, cancellationToken) ? LogLevel.Warning : LogLevel.Error;

        if (failed.EventId is null)
            logger.Log(level, exception, "{Provider} webhook failed: {Detail}", failed.Provider, failed.Detail);
        else
            logger.Log(level, exception, "{Provider} webhook {EventId} failed: {Detail}", failed.Provider, failed.EventId, failed.Detail);
    }

    private static bool IsCancelledRequest(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;

    private async Task WriteLogAsync(WebhookLogEntry entry)
    {
        if (log is null)
            return;

        // Not the request's token: the delivery happened, and its handlers ran, whether or not the
        // provider is still waiting for the answer.
        using var timeout = new CancellationTokenSource(LogWriteTimeout, timeProvider);
        try
        {
            // Waited on with the token too, so a store that ignores it can't hold the answer either.
            await log.WriteAsync(entry, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (timeout.IsCancellationRequested)
        {
            logger.LogError(
                exception,
                "Gave up writing the {Provider} delivery of {EventId} to the delivery log after {Seconds} seconds. The webhook's answer is unchanged.",
                entry.Provider, entry.EventId, LogWriteTimeout.TotalSeconds);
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
