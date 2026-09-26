namespace PaySignal.Tests.TestSupport;

/// <summary>Records the signals handled, in order, into a list the test supplies.</summary>
internal sealed class RecordingHandler<TSignal>(HandledSignals handled) : IPaymentHandler<TSignal>
    where TSignal : PaymentSignal
{
    public Task HandleAsync(TSignal signal, CancellationToken cancellationToken)
    {
        handled.Add($"{nameof(RecordingHandler<TSignal>)}:{typeof(TSignal).Name}");
        return Task.CompletedTask;
    }
}

/// <summary>A handler that always fails.</summary>
internal sealed class ThrowingHandler<TSignal>(HandledSignals handled) : IPaymentHandler<TSignal>
    where TSignal : PaymentSignal
{
    public Task HandleAsync(TSignal signal, CancellationToken cancellationToken)
    {
        handled.Add($"{nameof(ThrowingHandler<TSignal>)}:{typeof(TSignal).Name}");
        throw new InvalidOperationException("The handler failed on purpose.");
    }
}

/// <summary>What the handlers in a test saw, shared through the service container.</summary>
internal sealed class HandledSignals : List<string>
{
}
