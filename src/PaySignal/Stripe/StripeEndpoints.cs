using System.Text.Json;
using PaySignal.Setup;

namespace PaySignal.Stripe;

/// <summary>
/// Reading Stripe's webhook endpoints, and matching them to this app by path. Shared by the Setup check and
/// Reconciliation, so both agree on which endpoints are "this app's" rather than each drifting its own copy of the rule.
/// </summary>
/// <remarks>
/// Paddle's destinations are matched by their secret too; Stripe's can't be, since Stripe shows an endpoint's signing
/// secret only when the endpoint is made.
/// </remarks>
internal static class StripeEndpoints
{
    internal const string ReadPermission = "Webhook Endpoints: Read";

    /// <summary>Every webhook endpoint on the account in the key's mode. An account has a handful, never the thousand of the cap.</summary>
    public static async Task<IReadOnlyList<JsonElement>> ListAsync(StripeApiClient api, CancellationToken cancellationToken) =>
        (await api.ListAsync("/v1/webhook_endpoints", [], "list the webhook endpoints", ReadPermission, cancellationToken).ConfigureAwait(false))
        .Items;

    /// <summary>
    /// Whether the endpoint's URL path ends in the webhook path, on a segment boundary. Only the path: behind a CDN or
    /// gateway the app may see a different host from the one Stripe calls, and a gateway may strip a prefix the app
    /// never sees, such as an API Gateway stage. A trailing slash and letter case are ignored, as ASP.NET's routing
    /// ignores them.
    /// </summary>
    public static bool PointsAt(JsonElement endpoint, string webhookPath)
    {
        if (!Uri.TryCreate(endpoint.TextOf("url"), UriKind.Absolute, out var uri))
            return false;

        // The leading slash keeps it to a segment boundary: /x-paysignal/webhook/stripe does not end in
        // /paysignal/webhook/stripe.
        var ending = "/" + webhookPath.Trim('/');
        return uri.AbsolutePath.TrimEnd('/').EndsWith(ending, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether the endpoint's host is the one the admin page was opened at. Only a hint.</summary>
    public static bool AtHost(JsonElement endpoint, SetupCheckContext context) =>
        context.RequestHost is not null
        && Uri.TryCreate(endpoint.TextOf("url"), UriKind.Absolute, out var uri)
        && string.Equals(uri.Host, context.RequestHost, StringComparison.OrdinalIgnoreCase);
}
