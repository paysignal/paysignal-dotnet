namespace PaySignal.Stripe;

/// <summary>The result of checking a webhook's <c>Stripe-Signature</c> header.</summary>
internal enum StripeSignatureCheck
{
    Valid,
    SecretNotConfigured,
    NoSignature,
    Malformed,
    Stale,
    Mismatch,
}
