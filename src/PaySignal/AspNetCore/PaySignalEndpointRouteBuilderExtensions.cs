using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace PaySignal.AspNetCore;

/// <summary>Maps PaySignal's route.</summary>
public static class PaySignalEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps <c>POST {prefix}/webhook/{provider}</c>, one route serving every registered provider,
    /// and nothing else: the checkout, portal and activate endpoints are the app's own.
    /// </summary>
    /// <remarks>
    /// The route is anonymous — the provider's signature is its authentication — so it must also
    /// be exempt from any auth gateway, WAF or CORS rule the app has.
    /// </remarks>
    /// <param name="endpoints">The app's endpoint route builder.</param>
    /// <param name="prefix">The path the route sits under, for example <c>paysignal</c>.</param>
    /// <returns>The route's convention builder, for anything else the app wants to add to it.</returns>
    public static IEndpointConventionBuilder MapPaySignal(this IEndpointRouteBuilder endpoints, string prefix = "paysignal")
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(prefix);

        return endpoints
            .MapPost(
                $"{prefix.Trim('/')}/webhook/{{provider}}",
                async (string provider, HttpRequest request, IWebhookReceiver receiver, CancellationToken cancellationToken) =>
                {
                    var webhook = await WebhookRequestReader.ReadAsync(request, cancellationToken);
                    var status = await receiver.ReceiveAsync(provider, webhook, cancellationToken);
                    return Results.StatusCode(status.ToStatusCode());
                })
            .AllowAnonymous();
    }
}
