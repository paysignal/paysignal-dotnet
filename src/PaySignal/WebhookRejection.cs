namespace PaySignal;

/// <summary>Why a provider refused to accept a webhook.</summary>
public enum WebhookRejection
{
    /// <summary>The webhook secret is not configured, so nothing can be verified.</summary>
    SecretNotConfigured,

    /// <summary>The request carried no signature header.</summary>
    NoSignature,

    /// <summary>The signature header could not be read.</summary>
    Malformed,

    /// <summary>The signature was valid in form, but its timestamp is outside the tolerance.</summary>
    Stale,

    /// <summary>The signature did not match. In practice this means the wrong secret.</summary>
    Mismatch,
}
