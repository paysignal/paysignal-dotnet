using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PaySignal.Reconciliation;
using PaySignal.Setup;

namespace PaySignal.Stripe;

/// <summary>Registration for the Stripe provider.</summary>
public static class StripeServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Stripe provider and the HTTP client it calls Stripe through.
    /// </summary>
    /// <param name="builder">The builder returned by <c>AddPaySignal</c>.</param>
    /// <param name="section">
    /// The configuration section holding the settings. Defaults to <c>PaySignal:Stripe</c>; pass another for an app that
    /// already keeps them elsewhere, such as <c>Stripe</c>.
    /// </param>
    /// <returns>The same builder, for chaining.</returns>
    public static PaySignalBuilder AddStripe(this PaySignalBuilder builder, IConfiguration? section = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services
            .AddOptions<StripeOptions>()
            .Bind(section ?? builder.Configuration.GetSection(StripeOptions.SectionName))
            .ValidateOnStart();
        builder.Services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<StripeOptions>, StripeOptionsValidator>());

        // Configured when the client is created, not when it is registered, so the settings are read after the app
        // has finished building its configuration.
        builder.Services
            .AddHttpClient(StripeProvider.HttpClientName)
            .ConfigureHttpClient((services, client) =>
            {
                var options = services.GetRequiredService<IOptions<StripeOptions>>().Value;

                client.BaseAddress = new Uri(StripeApiClient.BaseAddress);

                // A slow Stripe holds the app's checkout endpoint, and the buyer at the button, this long at most.
                client.Timeout = StripeApiClient.RequestTimeout;

                // Pinned, as the webhook payloads are (Setup checks the endpoint's version), so the account's default
                // version can't change what PaySignal reads.
                client.DefaultRequestHeaders.Add("Stripe-Version", StripeApiClient.ApiVersion);

                if (!string.IsNullOrWhiteSpace(options.SecretKey))
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.SecretKey);
            });

        // Run by the admin area's Setup and Reconciliation pages; unused without them. Stripe has no API that sends an
        // endpoint a test event, so it registers no test-event sender, and the page doesn't offer it.
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IProviderSetupCheck, StripeSetupCheck>());
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IProviderReconciliationCheck, StripeReconciliationCheck>());

        return builder.AddProvider<StripeProvider>();
    }
}
