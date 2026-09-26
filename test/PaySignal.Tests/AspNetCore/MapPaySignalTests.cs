using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.AspNetCore;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.AspNetCore;

public class MapPaySignalTests
{
    private static async Task<HttpClient> ClientAsync(FakePaymentProvider provider, string prefix = "paysignal")
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<HandledSignals>();
        builder.Services
            .AddPaySignal(builder.Configuration)
            .WithProviders(provider)
            .AddHandler<Purchased, RecordingHandler<Purchased>>();

        var app = builder.Build();
        app.MapPaySignal(prefix);
        await app.StartAsync();

        return app.GetTestClient();
    }

    [Fact]
    public async Task a_webhook_for_a_registered_provider_is_accepted()
    {
        var client = await ClientAsync(new FakePaymentProvider("fake"));

        var response = await client.PostAsync("/paysignal/webhook/fake", new StringContent("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task a_webhook_for_a_provider_that_is_not_registered_is_not_found()
    {
        var client = await ClientAsync(new FakePaymentProvider("fake"));

        var response = await client.PostAsync("/paysignal/webhook/stripe", new StringContent("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task a_webhook_the_provider_refuses_is_unauthorized()
    {
        var provider = new FakePaymentProvider("fake")
        {
            Outcome = WebhookOutcome.Rejected(WebhookRejection.Mismatch, "signature did not match"),
        };
        var client = await ClientAsync(provider);

        var response = await client.PostAsync("/paysignal/webhook/fake", new StringContent("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task a_failing_handler_answers_500_so_the_provider_redelivers()
    {
        var provider = new FakePaymentProvider("fake") { Outcome = WebhookOutcome.Accepted(Signals.Purchased()) };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<HandledSignals>();
        builder.Services
            .AddPaySignal(builder.Configuration)
            .WithProviders(provider)
            .AddHandler<Purchased, ThrowingHandler<Purchased>>();
        var app = builder.Build();
        app.MapPaySignal();
        await app.StartAsync();

        var response = await app.GetTestClient().PostAsync("/paysignal/webhook/fake", new StringContent("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task the_prefix_is_configurable_and_slashes_are_tolerated()
    {
        var client = await ClientAsync(new FakePaymentProvider("fake"), prefix: "/api/v1/checkout/");

        var response = await client.PostAsync("/api/v1/checkout/webhook/fake", new StringContent("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
