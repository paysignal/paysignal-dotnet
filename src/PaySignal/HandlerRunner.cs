using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace PaySignal;

/// <summary>
/// Runs the handlers for one concrete signal type. The generic subclass exists so the handlers
/// can be resolved as <c>IPaymentHandler&lt;TSignal&gt;</c> without reflecting on every delivery.
/// </summary>
internal abstract class HandlerRunner
{
    public static HandlerRunner For(Type signalType) =>
        (HandlerRunner)Activator.CreateInstance(typeof(HandlerRunner<>).MakeGenericType(signalType))!;

    public abstract Task<DispatchOutcome> RunAsync(
        IServiceProvider services, PaymentSignal signal, ILogger logger, CancellationToken cancellationToken);
}

internal sealed class HandlerRunner<TSignal> : HandlerRunner
    where TSignal : PaymentSignal
{
    public override async Task<DispatchOutcome> RunAsync(
        IServiceProvider services, PaymentSignal signal, ILogger logger, CancellationToken cancellationToken)
    {
        var typed = (TSignal)signal;
        var handled = 0;
        var failed = 0;
        var outcomes = new List<HandlerOutcome>();

        var handlers = services.GetServices<IPaymentHandler<TSignal>>().ToList();
        if (handlers.Count == 0)
        {
            logger.LogInformation(
                "{Provider} {Signal} {EventId} txn={TransactionId} sub={SubscriptionId}: no handler is registered for it.",
                signal.Provider, typeof(TSignal).Name, signal.EventId, signal.Refs.TransactionId, signal.Refs.SubscriptionId);
        }

        foreach (var handler in handlers)
        {
            try
            {
                await handler.HandleAsync(typed, cancellationToken).ConfigureAwait(false);
                handled++;
                outcomes.Add(new HandlerOutcome(handler.GetType().Name, Succeeded: true));
                logger.LogInformation(
                    "{Provider} {Signal} {EventId} txn={TransactionId} sub={SubscriptionId}: {Handler} applied.",
                    signal.Provider, typeof(TSignal).Name, signal.EventId,
                    signal.Refs.TransactionId, signal.Refs.SubscriptionId, handler.GetType().Name);
            }
            // A failing handler must not stop the others: they run again on redelivery either way,
            // and one broken email should not leave a licence ungranted. A cancelled request is not
            // a handler failure, and is left to stop everything. Only the request's own token says
            // so: a handler whose HTTP call times out throws TaskCanceledException too, and that is
            // a failure like any other.
            catch (Exception exception) when (
                exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failed++;
                outcomes.Add(new HandlerOutcome(handler.GetType().Name, Succeeded: false, exception.GetType().Name));
                logger.LogError(
                    exception,
                    "{Provider} {Signal} {EventId} txn={TransactionId} sub={SubscriptionId}: {Handler} failed.",
                    signal.Provider, typeof(TSignal).Name, signal.EventId,
                    signal.Refs.TransactionId, signal.Refs.SubscriptionId, handler.GetType().Name);
            }
        }

        return new DispatchOutcome(handled, failed) { Handlers = outcomes };
    }
}
