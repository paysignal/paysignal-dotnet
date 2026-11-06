namespace PaySignal;

/// <summary>
/// Gets a signal to the handlers registered for it. The default runs them inside the webhook
/// request; an app that would rather queue supplies its own, which enqueues the signal and runs
/// the handlers from a worker. Serialised as a <see cref="PaymentSignal"/>, a signal is the spec's
/// <c>Signal</c> JSON, and reads back as the same signal.
/// </summary>
public interface ISignalDispatcher
{
    /// <summary>Delivers <paramref name="signal"/> to its handlers.</summary>
    /// <param name="signal">The signal to deliver.</param>
    /// <param name="cancellationToken">Cancels delivery.</param>
    /// <returns>
    /// Whether delivery succeeded. A failed outcome makes the webhook answer with a failure, so the
    /// provider redelivers the event.
    /// </returns>
    Task<DispatchOutcome> DispatchAsync(PaymentSignal signal, CancellationToken cancellationToken);
}
