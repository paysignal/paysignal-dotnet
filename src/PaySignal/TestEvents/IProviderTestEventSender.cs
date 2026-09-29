using PaySignal.Setup;

namespace PaySignal.TestEvents;

/// <summary>
/// Implemented by a provider that can simulate one of its own events against this app's destination — the
/// manual end-to-end check ("did a real webhook actually arrive and get handled?"), automated. A write:
/// unlike Setup and Reconciliation, sending a test event does something at the provider.
/// </summary>
public interface IProviderTestEventSender
{
    /// <summary>The provider's name, as <see cref="IPaymentProvider.Name"/> gives it.</summary>
    string Provider { get; }

    /// <summary>The event types this provider can simulate — the same ones its events map to a signal.</summary>
    IReadOnlyList<string> EventTypes { get; }

    /// <summary>
    /// Sends one. Every way it can fail to even start — no key, no matching destination, the provider
    /// unreachable — is a result with <see cref="TestEventResult.Ok"/> false, not an exception.
    /// </summary>
    /// <param name="context">Where this app expects the provider to deliver.</param>
    /// <param name="eventType">One of <see cref="EventTypes"/>.</param>
    /// <param name="cancellationToken">Cancels the call, including any wait for the provider's result.</param>
    /// <exception cref="ArgumentException"><paramref name="eventType"/> is not one of <see cref="EventTypes"/>.</exception>
    Task<TestEventResult> SendAsync(
        SetupCheckContext context, string eventType, CancellationToken cancellationToken = default);
}
