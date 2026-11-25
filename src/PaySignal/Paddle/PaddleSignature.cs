using System.Security.Cryptography;
using System.Text;

namespace PaySignal.Paddle;

/// <summary>
/// Checks the <c>Paddle-Signature</c> header: <c>ts=&lt;unix_timestamp&gt;;h1=&lt;hmac_sha256_hex&gt;</c>,
/// the HMAC taken over <c>&lt;ts&gt;:&lt;raw_request_body&gt;</c>.
/// </summary>
internal static class PaddleSignature
{
    /// <summary>
    /// Says whether the signature is good and, if not, which of the causes it was, checked in the
    /// order that points at the fix: no secret, an unsigned request, a header that cannot be
    /// read, a timestamp outside the tolerance — a replay, clock skew or a slow cold start — and
    /// finally an HMAC mismatch, which in practice means the wrong secret.
    /// </summary>
    public static SignatureCheck Check(
        string header, string body, string secret, DateTimeOffset now, TimeSpan tolerance)
    {
        if (string.IsNullOrEmpty(secret))
            return SignatureCheck.SecretNotConfigured;

        if (string.IsNullOrEmpty(header))
            return SignatureCheck.NoSignature;

        var timestamp = string.Empty;
        var digest = string.Empty;
        foreach (var part in header.Split(';'))
        {
            if (part.StartsWith("ts=", StringComparison.Ordinal))
                timestamp = part[3..];
            else if (part.StartsWith("h1=", StringComparison.Ordinal))
                digest = part[3..];
        }

        if (!long.TryParse(timestamp, out var unix))
            return SignatureCheck.Malformed;

        // Rejecting old timestamps is what stops a captured webhook being replayed. Whole seconds
        // on both sides, as Paddle signs them. Compared against a window around now rather than by
        // subtracting, which overflows for a timestamp near long.MinValue.
        var nowSeconds = now.ToUnixTimeSeconds();
        var toleranceSeconds = (long)tolerance.TotalSeconds;
        if (unix < nowSeconds - toleranceSeconds || unix > nowSeconds + toleranceSeconds)
            return SignatureCheck.Stale;

        if (string.IsNullOrEmpty(digest))
            return SignatureCheck.Mismatch;

        var computed = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes($"{timestamp}:{body}"));

        byte[] provided;
        try
        {
            provided = Convert.FromHexString(digest);
        }
        catch (FormatException)
        {
            return SignatureCheck.Mismatch;
        }

        return CryptographicOperations.FixedTimeEquals(computed, provided)
            ? SignatureCheck.Valid
            : SignatureCheck.Mismatch;
    }

    /// <summary>True when the signature is good and its timestamp is inside the tolerance.</summary>
    public static bool Verify(string header, string body, string secret, DateTimeOffset now, TimeSpan tolerance) =>
        Check(header, body, secret, now, tolerance) == SignatureCheck.Valid;
}
