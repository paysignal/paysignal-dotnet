namespace PaySignal;

/// <summary>How a webhook was received, in terms the host maps to an HTTP status.</summary>
public enum WebhookStatus
{
    /// <summary>Verified and delivered, or verified and nothing wanted it. Answer 200.</summary>
    Accepted,

    /// <summary>Failed verification. Answer 401.</summary>
    Rejected,

    /// <summary>Addressed to a provider that is not registered. Answer 404.</summary>
    UnknownProvider,

    /// <summary>Verified, but a handler failed. Answer 500 so the provider redelivers the event.</summary>
    HandlerFailed,
}
