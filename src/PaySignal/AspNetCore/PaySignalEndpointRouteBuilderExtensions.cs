using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PaySignal.AspNetCore;

/// <summary>Maps PaySignal's routes.</summary>
public static class PaySignalEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps <c>POST {prefix}/webhook/{provider}</c>, one route serving every registered provider, and,
    /// once <see cref="PaySignalAdminExtensions.AddAdmin"/> was called with
    /// <see cref="AdminOptions.AllowAccess"/>, the admin area at <c>{prefix}/admin</c>. Nothing else:
    /// the checkout, portal and activate endpoints are the app's own.
    /// </summary>
    /// <remarks>
    /// The webhook route is anonymous — the provider's signature is its authentication — so it must
    /// also be exempt from any auth gateway, WAF or CORS rule the app has. It stops reading a body as soon
    /// as it passes <see cref="PaySignalOptions.MaxWebhookBodyBytes"/>, and answers 413 to it.
    /// </remarks>
    /// <param name="endpoints">The app's endpoint route builder.</param>
    /// <param name="prefix">The path the routes sit under, for example <c>paysignal</c>.</param>
    /// <returns>
    /// The webhook route's convention builder, for anything else the app wants to add to it. The admin
    /// area carries its own filters and is not part of it.
    /// </returns>
    public static IEndpointConventionBuilder MapPaySignal(this IEndpointRouteBuilder endpoints, string prefix = "paysignal")
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(prefix);

        var root = prefix.Trim('/');
        AdminEndpoints.Map(endpoints, root);

        return endpoints
            .MapPost(
                $"{root}/webhook/{{provider}}",
                async (
                    string provider,
                    HttpRequest request,
                    IWebhookReceiver receiver,
                    IOptions<PaySignalOptions> options,
                    ILogger<WebhookReceiver> logger,
                    CancellationToken cancellationToken) =>
                {
                    var limit = options.Value.MaxWebhookBodyBytes;
                    var webhook = await WebhookRequestReader.ReadAsync(request, limit, cancellationToken);
                    if (webhook is null)
                    {
                        // Its only trace on this side: it never reaches the receiver or the delivery log.
                        logger.LogWarning(
                            "Refused a {Provider} webhook larger than MaxWebhookBodyBytes ({Limit} bytes), not read in full or verified.",
                            provider, limit);
                        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                    }

                    var status = await receiver.ReceiveAsync(provider, webhook, cancellationToken);
                    return Results.StatusCode(status.ToStatusCode());
                })
            .AllowAnonymous();
    }
}
