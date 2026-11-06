namespace PaySignal.Tests.TestSupport;

/// <summary>An app's own dispatcher that fails, as one whose queue is down would.</summary>
internal sealed class ThrowingDispatcher : ISignalDispatcher
{
    public Task<DispatchOutcome> DispatchAsync(PaymentSignal signal, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The queue is down.");
}
