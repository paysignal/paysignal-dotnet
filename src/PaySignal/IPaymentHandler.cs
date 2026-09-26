namespace PaySignal;

/// <summary>
/// The app's reaction to one kind of <see cref="PaymentSignal"/>. Register any number for a
/// signal with <c>AddHandler</c>, and none for signals the app does not care about.
/// </summary>
/// <remarks>
/// A handler that throws makes the webhook answer with a failure, and the provider redelivers
/// the whole event, so every handler for it runs again. Set state from the signal rather than
/// incrementing it, and queue slow work instead of doing it here.
/// </remarks>
/// <typeparam name="TSignal">The signal this handler reacts to.</typeparam>
public interface IPaymentHandler<in TSignal>
    where TSignal : PaymentSignal
{
    /// <summary>Reacts to <paramref name="signal"/>. Throw to have the provider redeliver it.</summary>
    Task HandleAsync(TSignal signal, CancellationToken cancellationToken);
}
