using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PaySignal.Paddle;

/// <summary>
/// Matching a Paddle notification destination to this app: by path, then by which one signs with this
/// app's secret. Shared by the Setup check, Reconciliation and the test-event sender, so all three agree
/// on which destination is "this app's" rather than each drifting its own copy of the rule.
/// </summary>
internal static class PaddleDestinationMatch
{
    /// <summary>
    /// Whether the destination's URL ends in the webhook path. Only the path: behind a CDN or gateway the
    /// app may see a different host from the one Paddle calls. A trailing slash and letter case are
    /// ignored, as ASP.NET's routing ignores them.
    /// </summary>
    public static bool PointsAt(JsonElement destination, string webhookPath) =>
        Uri.TryCreate(destination.TextOf("destination"), UriKind.Absolute, out var uri)
        && string.Equals(uri.AbsolutePath.TrimEnd('/'), webhookPath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Compared in constant time, so the answer's timing says nothing about how much of the secret
    /// matched. The destination's secret is read here and nowhere else, and never leaves this method.
    /// </summary>
    public static bool SignsWith(JsonElement destination, string? secret)
    {
        if (string.IsNullOrEmpty(secret) || destination.TextOf("endpoint_secret_key") is not { } theirs)
            return false;

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(theirs), Encoding.UTF8.GetBytes(secret));
    }
}
