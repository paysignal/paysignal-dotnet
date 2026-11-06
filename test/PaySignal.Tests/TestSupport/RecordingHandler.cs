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

/// <summary>A handler whose own HTTP call times out, which HttpClient reports as a cancellation.</summary>
internal sealed class TimingOutHandler<TSignal>(HandledSignals handled) : IPaymentHandler<TSignal>
    where TSignal : PaymentSignal
{
    public Task HandleAsync(TSignal signal, CancellationToken cancellationToken)
    {
        handled.Add($"{nameof(TimingOutHandler<TSignal>)}:{typeof(TSignal).Name}");
        throw new TaskCanceledException(
            "The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.",
            new TimeoutException());
    }
}

/// <summary>A handler during which the request is cancelled, as when the provider hangs up.</summary>
internal sealed class CancellingHandler<TSignal>(HandledSignals handled, RequestCancellation request) : IPaymentHandler<TSignal>
    where TSignal : PaymentSignal
{
    public Task HandleAsync(TSignal signal, CancellationToken cancellationToken)
    {
        handled.Add($"{nameof(CancellingHandler<TSignal>)}:{typeof(TSignal).Name}");
        request.Source.Cancel();
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}

/// <summary>The request's cancellation, for a test to pass its token to the receiver and a handler to trigger it.</summary>
internal sealed class RequestCancellation
{
    public CancellationTokenSource Source { get; } = new();
}

/// <summary>What the handlers in a test saw, shared through the service container.</summary>
internal sealed class HandledSignals : List<string>
{
}
