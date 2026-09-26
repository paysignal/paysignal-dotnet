using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace PaySignal;

/// <summary>The default dispatcher: runs every handler for the signal inside the webhook request, in registration order.</summary>
internal sealed class InlineSignalDispatcher(IServiceProvider services, ILogger<InlineSignalDispatcher> logger)
    : ISignalDispatcher
{
    private static readonly ConcurrentDictionary<Type, HandlerRunner> Runners = new();

    public Task<DispatchOutcome> DispatchAsync(PaymentSignal signal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signal);

        var runner = Runners.GetOrAdd(signal.GetType(), HandlerRunner.For);
        return runner.RunAsync(services, signal, logger, cancellationToken);
    }
}
