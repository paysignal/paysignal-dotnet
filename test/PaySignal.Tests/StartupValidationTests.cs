using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PaySignal.Paddle;

namespace PaySignal.Tests;

/// <summary>Settings that would fail only once used stop the app as it starts instead.</summary>
public class StartupValidationTests
{
    private static async Task StartAsync(params KeyValuePair<string, string?>[] settings)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddPaySignal(builder.Configuration).AddPaddle();

        using var host = builder.Build();
        await host.StartAsync();
        await host.StopAsync();
    }

    [Fact]
    public async Task the_default_settings_start()
    {
        var start = () => StartAsync();

        await start.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task a_tolerance_that_is_not_above_zero_stops_the_app_at_startup(string tolerance)
    {
        var start = () => StartAsync(new KeyValuePair<string, string?>("PaySignal:Paddle:WebhookToleranceSeconds", tolerance));

        (await start.Should().ThrowAsync<OptionsValidationException>()).Which.Message.Should().Be(
            $"Paddle's WebhookToleranceSeconds is {tolerance}, but must be above 0: nearly every webhook would be rejected as stale.");
    }

    [Theory]
    [InlineData("api.paddle.com")]
    [InlineData("/paddle")]
    [InlineData("ftp://api.paddle.com")]
    public async Task an_api_url_that_is_not_an_absolute_web_address_stops_the_app_at_startup(string apiUrl)
    {
        var start = () => StartAsync(new KeyValuePair<string, string?>("PaySignal:Paddle:ApiUrl", apiUrl));

        (await start.Should().ThrowAsync<OptionsValidationException>()).Which.Message.Should().Be(
            $"Paddle's ApiUrl is '{apiUrl}', but must be an absolute http or https address, "
            + "such as https://api.paddle.com or https://sandbox-api.paddle.com.");
    }

    [Fact]
    public async Task settings_read_from_another_section_are_checked_too()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Paddle:WebhookToleranceSeconds", "0")]);
        builder.Services.AddPaySignal(builder.Configuration).AddPaddle(builder.Configuration.GetSection("Paddle"));
        using var host = builder.Build();

        var start = () => host.StartAsync();

        await start.Should().ThrowAsync<OptionsValidationException>();
    }

    [Fact]
    public async Task a_body_limit_that_is_not_above_zero_stops_the_app_at_startup()
    {
        var start = () => StartAsync(new KeyValuePair<string, string?>("PaySignal:MaxWebhookBodyBytes", "0"));

        (await start.Should().ThrowAsync<OptionsValidationException>()).Which.Message.Should().Be(
            "PaySignal's MaxWebhookBodyBytes must be above 0: it is the largest webhook body the route reads.");
    }
}
