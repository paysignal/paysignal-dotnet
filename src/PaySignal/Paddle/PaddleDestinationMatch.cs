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
    /// Whether the destination's URL path ends in the webhook path, on a segment boundary. Only the path:
    /// behind a CDN or gateway the app may see a different host from the one Paddle calls, and a gateway
    /// may strip a prefix the app never sees, such as an API Gateway stage (<c>/prod/paysignal/webhook/paddle</c>
    /// reaching the app as <c>/paysignal/webhook/paddle</c>). A trailing slash and letter case are ignored,
    /// as ASP.NET's routing ignores them.
    /// </summary>
    public static bool PointsAt(JsonElement destination, string webhookPath)
    {
        if (!Uri.TryCreate(destination.TextOf("destination"), UriKind.Absolute, out var uri))
            return false;

        // The leading slash keeps it to a segment boundary: /x-paysignal/webhook/paddle does not end in
        // /paysignal/webhook/paddle.
        var ending = "/" + webhookPath.Trim('/');
        return uri.AbsolutePath.TrimEnd('/').EndsWith(ending, StringComparison.OrdinalIgnoreCase);
    }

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
