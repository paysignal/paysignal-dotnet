using System.Security.Cryptography;
using System.Text;

namespace PaySignal.Stripe;

/// <summary>
/// Checks the <c>Stripe-Signature</c> header: <c>t=&lt;unix_timestamp&gt;,v1=&lt;hmac_sha256_hex&gt;</c>, with more
/// <c>v1</c> entries while a secret is being rolled, and a <c>v0</c> one that is ignored. The HMAC is taken over
/// <c>&lt;t&gt;.&lt;raw_request_body&gt;</c>, keyed with the endpoint's <c>whsec_…</c> secret as it is written.
/// </summary>
internal static class StripeSignature
{
    /// <summary>
    /// Says whether the signature is good and, if not, which of the causes it was, checked in the order that points
    /// at the fix: no secret, an unsigned request, a header that cannot be read, a timestamp outside the tolerance (a
    /// replay, clock skew or a slow cold start), and finally no <c>v1</c> that matches, which in practice means the
    /// wrong secret.
    /// </summary>
    public static StripeSignatureCheck Check(string header, string body, string secret, DateTimeOffset now, TimeSpan tolerance)
    {
        if (string.IsNullOrEmpty(secret))
            return StripeSignatureCheck.SecretNotConfigured;

        if (string.IsNullOrEmpty(header))
            return StripeSignatureCheck.NoSignature;

        string? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(','))
        {
            var item = part.Trim();
            if (item.StartsWith("t=", StringComparison.Ordinal))
                timestamp = item[2..];
            else if (item.StartsWith("v1=", StringComparison.Ordinal))
                signatures.Add(item[3..]);
        }

        if (!long.TryParse(timestamp, out var unix))
            return StripeSignatureCheck.Malformed;

        // Rejecting old timestamps is what stops a captured webhook being replayed. Compared as a range rather than a
        // difference, which an unsigned request's extreme t could overflow.
        var nowSeconds = now.ToUnixTimeSeconds();
        var toleranceSeconds = (long)tolerance.TotalSeconds;
        if (unix < nowSeconds - toleranceSeconds || unix > nowSeconds + toleranceSeconds)
            return StripeSignatureCheck.Stale;

        var computed = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));

        // While a secret is rolled, Stripe signs with each active one for up to a day: any v1 may be the match.
        foreach (var signature in signatures)
        {
            byte[] provided;
            try
            {
                provided = Convert.FromHexString(signature);
            }
            catch (FormatException)
            {
                continue;
            }

            if (CryptographicOperations.FixedTimeEquals(computed, provided))
                return StripeSignatureCheck.Valid;
        }

        return StripeSignatureCheck.Mismatch;
    }
}
