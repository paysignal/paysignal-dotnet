using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.Paddle;

namespace PaySignal.Tests.Paddle;

public class AddPaddleTests
{
    private static ServiceProvider Build(
        Func<IConfiguration, IConfiguration?>? section = null, params KeyValuePair<string, string?>[] settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPaySignal(configuration).AddPaddle(section?.Invoke(configuration));
        return services.BuildServiceProvider();
    }

    [Fact]
    public void the_provider_is_registered_and_reached_through_the_service()
    {
        using var host = Build(settings: new KeyValuePair<string, string?>("PaySignal:Paddle:ApiKey", "key"));
        using var scope = host.CreateScope();

        scope.ServiceProvider.GetRequiredService<IPaySignal>().Should().NotBeNull();
        scope.ServiceProvider.GetServices<IPaymentProvider>().Should().ContainSingle()
            .Which.Name.Should().Be("paddle");
    }

    [Fact]
    public void settings_are_read_from_the_paysignal_section_by_default()
    {
        using var host = Build(settings: [
            new("PaySignal:Paddle:ApiKey", "key"),
            new("PaySignal:Paddle:WebhookSecret", "whsec"),
            new("PaySignal:Paddle:WebhookToleranceSeconds", "300"),
        ]);

        var options = host.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaddleOptions>>().Value;

        options.ApiKey.Should().Be("key");
        options.WebhookSecret.Should().Be("whsec");
        options.WebhookToleranceSeconds.Should().Be(300);
    }

    [Fact]
    public void an_app_that_keeps_its_settings_elsewhere_can_point_at_them()
    {
        using var host = Build(
            configuration => configuration.GetSection("Paddle"),
            new KeyValuePair<string, string?>("Paddle:ApiKey", "portal-key"));

        var options = host.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaddleOptions>>().Value;

        options.ApiKey.Should().Be("portal-key");
    }

    [Fact]
    public void the_http_client_points_at_the_configured_environment_with_the_key_as_a_bearer_token()
    {
        using var host = Build(settings: [
            new("PaySignal:Paddle:ApiKey", "pdl_key"),
            new("PaySignal:Paddle:ApiUrl", "https://sandbox-api.paddle.com"),
        ]);

        var client = host.GetRequiredService<IHttpClientFactory>().CreateClient(PaddleProvider.HttpClientName);

        client.BaseAddress.Should().Be(new Uri("https://sandbox-api.paddle.com"));
        client.DefaultRequestHeaders.Authorization!.Scheme.Should().Be("Bearer");
        client.DefaultRequestHeaders.Authorization.Parameter.Should().Be("pdl_key");
    }

    [Fact]
    public void the_http_client_defaults_to_the_live_api_and_sends_no_credentials_without_a_key()
    {
        using var host = Build();

        var client = host.GetRequiredService<IHttpClientFactory>().CreateClient(PaddleProvider.HttpClientName);

        client.BaseAddress.Should().Be(new Uri("https://api.paddle.com"));
        client.DefaultRequestHeaders.Authorization.Should().BeNull();
    }

    [Fact]
    public void the_http_client_gives_up_on_paddle_after_ten_seconds()
    {
        using var host = Build();

        var client = host.GetRequiredService<IHttpClientFactory>().CreateClient(PaddleProvider.HttpClientName);

        client.Timeout.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void the_http_client_asks_for_version_1_of_paddles_api()
    {
        using var host = Build();

        var client = host.GetRequiredService<IHttpClientFactory>().CreateClient(PaddleProvider.HttpClientName);

        client.DefaultRequestHeaders.GetValues("Paddle-Version").Should().Equal("1");
    }

    [Fact]
    public void a_blank_api_url_falls_back_to_the_live_api()
    {
        using var host = Build(settings: new KeyValuePair<string, string?>("PaySignal:Paddle:ApiUrl", " "));

        var client = host.GetRequiredService<IHttpClientFactory>().CreateClient(PaddleProvider.HttpClientName);

        client.BaseAddress.Should().Be(new Uri("https://api.paddle.com"));
    }
}
