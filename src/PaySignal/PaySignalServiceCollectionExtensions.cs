using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace PaySignal;

/// <summary>Registration for the parts of PaySignal that do not depend on a provider.</summary>
public static class PaySignalServiceCollectionExtensions
{
    /// <summary>
    /// Adds PaySignal: the calls to the provider, the webhook receiver and the dispatcher. Follow
    /// it with a provider, for example <c>AddPaddle()</c>, and the handlers the app wants.
    /// </summary>
    /// <param name="services">The app's service collection.</param>
    /// <param name="configuration">The app's configuration; the <c>PaySignal</c> section is read from it.</param>
    /// <returns>A builder for registering the provider and handlers.</returns>
    public static PaySignalBuilder AddPaySignal(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<PaySignalOptions>()
            .Bind(configuration.GetSection(PaySignalOptions.SectionName))
            .Validate(
                options => options.MaxWebhookBodyBytes > 0,
                "PaySignal's MaxWebhookBodyBytes must be above 0: it is the largest webhook body the route reads.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ProviderResolver>();
        services.TryAddScoped<IPaySignal, PaySignalService>();
        services.TryAddScoped<IWebhookReceiver, WebhookReceiver>();

        // One per request, shared by the handlers that link records and the receiver that logs them.
        services.TryAddScoped<WebhookDelivery>();
        services.TryAddScoped<IWebhookDelivery>(provider => provider.GetRequiredService<WebhookDelivery>());

        // Replaceable: an app that queues instead of running handlers inline registers its own first.
        services.TryAddScoped<ISignalDispatcher, InlineSignalDispatcher>();

        return new PaySignalBuilder(services, configuration);
    }
}
