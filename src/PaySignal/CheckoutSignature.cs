using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PaySignal;

/// <summary>
/// The MAC a provider stamps on a checkout's own data, and checks on the payment that comes back. It is the
/// proof that the subject, the item, the app data and the price were set by the app's server. A buyer can
/// open a checkout in the browser with any price and any data, but cannot sign it.
/// </summary>
/// <remarks>
/// Version 1 is an HMAC-SHA256, keyed with the UTF-8 bytes of the signing key, over these fields in this
/// order: <c>v1</c>, the price id, the subject, the item, then each app data key and its value, ordered by
/// key (ordinal). Each field is written as its UTF-8 byte length in decimal, a colon, then its UTF-8 bytes,
/// so no value can run into the next whatever it holds. The signature is <c>v1:</c> and the lowercase hex
/// of the hash. A checkout can be paid long after it was signed, so a change to this format takes a new
/// version beside this one, never a change to it.
/// <para>
/// The item was called the plan before the first release. The signed bytes name no field, so the rename left
/// the format at <c>v1</c>; only the <c>custom_data</c> key changed, from <c>plan</c> to <c>item</c>, and a
/// checkout stamped under the old key is not recognised. No such checkout is live.
/// </para>
/// </remarks>
internal static class CheckoutSignature
{
    private const string Version = "v1";

    /// <summary>The signature of one checkout's data.</summary>
    /// <param name="signingKey">The app's checkout signing key.</param>
    /// <param name="priceId">The provider's id for the price the checkout is for.</param>
    /// <param name="subject">The app's id for the buyer.</param>
    /// <param name="item">The app's id for what is bought.</param>
    /// <param name="appData">The app's other keys and values, sent with the checkout.</param>
    public static string Sign(
        string signingKey, string priceId, string subject, string item, IReadOnlyDictionary<string, string> appData)
    {
        ArgumentException.ThrowIfNullOrEmpty(signingKey);
        ArgumentNullException.ThrowIfNull(appData);

        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingKey), Message(priceId, subject, item, appData));
        return $"{Version}:{Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    /// <summary>
    /// Whether a signature is the one <see cref="Sign"/> gives for this data. Compared in constant time, so
    /// how long the comparison takes says nothing about how much of a forged signature was right.
    /// </summary>
    public static bool Verifies(
        string signature,
        string signingKey,
        string priceId,
        string subject,
        string item,
        IReadOnlyDictionary<string, string> appData)
    {
        ArgumentNullException.ThrowIfNull(signature);

        var expected = Encoding.UTF8.GetBytes(Sign(signingKey, priceId, subject, item, appData));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(signature));
    }

    private static byte[] Message(string priceId, string subject, string item, IReadOnlyDictionary<string, string> appData)
    {
        using var message = new MemoryStream();

        Write(message, Version);
        Write(message, priceId);
        Write(message, subject);
        Write(message, item);
        foreach (var (key, value) in appData.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            Write(message, key);
            Write(message, value);
        }

        return message.ToArray();
    }

    private static void Write(MemoryStream message, string field)
    {
        var bytes = Encoding.UTF8.GetBytes(field);
        message.Write(Encoding.ASCII.GetBytes(bytes.Length.ToString(CultureInfo.InvariantCulture) + ":"));
        message.Write(bytes);
    }
}
