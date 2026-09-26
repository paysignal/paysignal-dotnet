namespace PaySignal.Paddle;

/// <summary>The result of checking a webhook's signature.</summary>
internal enum SignatureCheck
{
    Valid,
    SecretNotConfigured,
    NoSignature,
    Malformed,
    Stale,
    Mismatch,
}
