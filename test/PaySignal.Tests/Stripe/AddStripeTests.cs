using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PaySignal.Paddle;
using PaySignal.Reconciliation;
using PaySignal.Setup;
using PaySignal.Stripe;
using PaySignal.TestEvents;

namespace PaySignal.Tests.Stripe;

public class AddStripeTests
{
    private static ServiceProvider Build(
        Func<IConfiguration, IConfiguration?>? section = null, params KeyValuePair<string, string?>[] settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPaySignal(configuration).AddStripe(section?.Invoke(configuration));
        return services.BuildServiceProvider();
    }

    [Fact]
    public void the_provider_is_registered_and_reached_through_the_service()
    {
        using var host = Build(settings: new KeyValuePair<string, string?>("PaySignal:Stripe:SecretKey", "sk_test_key"));
        using var scope = host.CreateScope();

        scope.ServiceProvider.GetRequiredService<IPaySignal>().Should().NotBeNull();
        scope.ServiceProvider.GetServices<IPaymentProvider>().Should().ContainSingle().Which.Name.Should().Be("stripe");
    }

    [Fact]
    public void settings_are_read_from_the_paysignal_section_by_default()
    {
        using var host = Build(settings: [
            new("PaySignal:Stripe:SecretKey", "sk_test_key"),
            new("PaySignal:Stripe:WebhookSecret", "whsec_1"),
            new("PaySignal:Stripe:CheckoutSigningKey", "signing"),
            new("PaySignal:Stripe:WebhookToleranceSeconds", "60"),
        ]);

        var options = host.GetRequiredService<IOptions<StripeOptions>>().Value;

        options.SecretKey.Should().Be("sk_test_key");
        options.WebhookSecret.Should().Be("whsec_1");
        options.CheckoutSigningKey.Should().Be("signing");
        options.WebhookToleranceSeconds.Should().Be(60);
    }

    [Fact]
    public void the_tolerance_defaults_to_five_minutes_as_stripes_own_libraries_allow()
    {
        using var host = Build();

        host.GetRequiredService<IOptions<StripeOptions>>().Value.WebhookToleranceSeconds.Should().Be(300);
    }

    [Fact]
    public void an_app_that_keeps_its_settings_elsewhere_can_point_at_them()
    {
        using var host = Build(
            configuration => configuration.GetSection("Stripe"),
            new KeyValuePair<string, string?>("Stripe:SecretKey", "sk_test_elsewhere"));

        host.GetRequiredService<IOptions<StripeOptions>>().Value.SecretKey.Should().Be("sk_test_elsewhere");
    }

    [Fact]
    public void the_http_client_calls_stripe_with_the_key_the_pinned_version_and_a_time_limit()
    {
        using var host = Build(settings: new KeyValuePair<string, string?>("PaySignal:Stripe:SecretKey", "sk_test_key"));

        var client = host.GetRequiredService<IHttpClientFactory>().CreateClient(StripeProvider.HttpClientName);

        client.BaseAddress.Should().Be(new Uri("https://api.stripe.com"));
        client.DefaultRequestHeaders.Authorization!.Scheme.Should().Be("Bearer");
        client.DefaultRequestHeaders.Authorization.Parameter.Should().Be("sk_test_key");
        client.DefaultRequestHeaders.GetValues("Stripe-Version").Should().Equal(StripeProvider.ApiVersion);
        client.Timeout.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void without_a_key_the_client_sends_no_credentials()
    {
        using var host = Build();

        var client = host.GetRequiredService<IHttpClientFactory>().CreateClient(StripeProvider.HttpClientName);

        client.DefaultRequestHeaders.Authorization.Should().BeNull();
    }

    [Fact]
    public void the_admin_area_gets_setup_and_reconciliation_but_no_test_event_sender()
    {
        using var host = Build();
        using var scope = host.CreateScope();

        scope.ServiceProvider.GetServices<IProviderSetupCheck>().Should().ContainSingle().Which.Provider.Should().Be("stripe");
        scope.ServiceProvider.GetServices<IProviderReconciliationCheck>().Should().ContainSingle().Which.Provider.Should().Be("stripe");
        scope.ServiceProvider.GetServices<IProviderTestEventSender>().Should().BeEmpty();
    }

    [Fact]
    public void stripe_and_paddle_register_side_by_side()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPaySignal(configuration).AddPaddle().AddStripe();
        using var host = services.BuildServiceProvider();
        using var scope = host.CreateScope();

        scope.ServiceProvider.GetServices<IPaymentProvider>().Select(p => p.Name).Should().BeEquivalentTo("paddle", "stripe");
        scope.ServiceProvider.GetServices<IProviderSetupCheck>().Should().HaveCount(2);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task a_tolerance_that_is_not_above_zero_stops_the_app_at_startup(string tolerance)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection([new("PaySignal:Stripe:WebhookToleranceSeconds", tolerance)]);
        builder.Services.AddPaySignal(builder.Configuration).AddStripe();
        using var host = builder.Build();

        var start = () => host.StartAsync();

        (await start.Should().ThrowAsync<OptionsValidationException>()).Which.Message.Should().Be(
            $"Stripe's WebhookToleranceSeconds is {tolerance}, but must be above 0: nearly every webhook would be rejected as stale.");
    }
}
