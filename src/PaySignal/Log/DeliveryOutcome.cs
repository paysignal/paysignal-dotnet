namespace PaySignal.Log;

/// <summary>How a delivery ended, as the delivery log keeps it.</summary>
public enum DeliveryOutcome
{
    /// <summary>Verified, raised a signal, and every handler for it succeeded (or there were none).</summary>
    Accepted,

    /// <summary>Verified and acknowledged, but raised no signal. The entry's detail says why.</summary>
    Ignored,

    /// <summary>Failed verification: the wrong secret, a stale timestamp, or no signature. Its body was not read.</summary>
    Rejected,

    /// <summary>Addressed to a provider that is not registered: the webhook URL names the wrong one.</summary>
    UnknownProvider,

    /// <summary>Verified and raised a signal, but a handler failed, so the provider was asked to redeliver.</summary>
    HandlerFailed,
}
