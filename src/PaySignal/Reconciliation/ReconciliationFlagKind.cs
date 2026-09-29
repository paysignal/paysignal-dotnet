namespace PaySignal.Reconciliation;

/// <summary>What kind of mismatch a <see cref="ReconciliationFlag"/> reports.</summary>
public enum ReconciliationFlagKind
{
    /// <summary>The provider recorded an event PaySignal maps, but never sent a notification for it to this app's destination — usually because the destination is not subscribed to it.</summary>
    EventNeverSent,

    /// <summary>The provider marked a notification to this app's destination as delivered, but no attempt for it is in the log — the delivery went elsewhere, or never reached this app.</summary>
    DeliveredNotLogged,

    /// <summary>A delivery arrived and was rejected: the wrong secret or a stale timestamp, most often.</summary>
    Rejected,

    /// <summary>A delivery arrived, was verified, but a handler failed, so the provider was asked to redeliver.</summary>
    HandlerFailed,
}
