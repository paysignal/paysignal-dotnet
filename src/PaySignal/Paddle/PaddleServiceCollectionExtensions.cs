using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PaySignal.Reconciliation;
using PaySignal.Setup;
using PaySignal.TestEvents;

namespace PaySignal.Paddle;

/// <summary>Registration for the Paddle provider.</summary>
public static class PaddleServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Paddle provider and the HTTP client it calls Paddle through.
    /// </summary>
    /// <param name="builder">The builder returned by <c>AddPaySignal</c>.</param>
    /// <param name="section">
    /// The configuration section holding the settings. Defaults to <c>PaySignal:Paddle</c>; pass
    /// another for an app that already keeps them elsewhere, such as <c>Paddle</c>.
    /// </param>
    /// <returns>The same builder, for chaining.</returns>
    public static PaySignalBuilder AddPaddle(this PaySignalBuilder builder, IConfiguration? section = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services
            .AddOptions<PaddleOptions>()
            .Bind(section ?? builder.Configuration.GetSection(PaddleOptions.SectionName))
            .ValidateOnStart();
        builder.Services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<PaddleOptions>, PaddleOptionsValidator>());

        // Configured when the client is created, not when it is registered, so the settings are
        // read after the app has finished building its configuration.
        builder.Services
            .AddHttpClient(PaddleProvider.HttpClientName)
            .ConfigureHttpClient((services, client) =>
            {
                var options = services.GetRequiredService<IOptions<PaddleOptions>>().Value;

                client.BaseAddress = new Uri(
                    string.IsNullOrWhiteSpace(options.ApiUrl) ? PaddleOptions.DefaultApiUrl : options.ApiUrl);

                // A slow Paddle holds the app's checkout endpoint, and the buyer at the button, this long at most.
                client.Timeout = PaddleApiClient.RequestTimeout;

                // Pinned, as the webhook payloads are (Setup checks that), so the account's default version
                // can't change what PaySignal reads.
                client.DefaultRequestHeaders.Add("Paddle-Version", PaddleApiClient.ApiVersion);

                if (!string.IsNullOrWhiteSpace(options.ApiKey))
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            });

        // Run by the admin area's Setup, Reconciliation and Send test event pages; unused without them.
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IProviderSetupCheck, PaddleSetupCheck>());
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IProviderReconciliationCheck, PaddleReconciliationCheck>());
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IProviderTestEventSender, PaddleTestEventSender>());

        return builder.AddProvider<PaddleProvider>();
    }
}
