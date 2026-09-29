using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.AspNetCore;
using PaySignal.Setup;

namespace PaySignal.Tests.AspNetCore;

/// <summary>The Setup page's API: <c>GET {prefix}/admin/api/setup</c>.</summary>
public class AdminSetupTests
{
    private static async Task<(HttpClient Client, RecordingCheck Check)> HostAsync(
        string prefix = "paysignal", bool allowed = true, bool withCheck = true)
    {
        var check = new RecordingCheck();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        if (withCheck)
            builder.Services.AddSingleton<IProviderSetupCheck>(check);
        builder.Services.AddPaySignal(builder.Configuration)
            .AddAdmin(admin => admin.AllowAccess(_ => ValueTask.FromResult(allowed)));

        var app = builder.Build();
        app.MapPaySignal(prefix);
        await app.StartAsync();

        return (app.GetTestClient(), check);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact]
    public async Task each_provider_is_checked_against_the_webhook_path_this_app_answers_at()
    {
        var (client, check) = await HostAsync();

        await client.GetAsync("/paysignal/admin/api/setup");

        check.Seen.Should().Be(new SetupCheckContext("/paysignal/webhook/fake", "localhost"));
    }

    [Fact]
    public async Task the_webhook_path_follows_the_prefix_even_when_there_is_none()
    {
        var (client, check) = await HostAsync(prefix: "");

        await client.GetAsync("/admin/api/setup");

        check.Seen!.WebhookPath.Should().Be("/webhook/fake");
    }

    [Fact]
    public async Task the_report_reaches_the_page_in_its_own_json()
    {
        var (client, _) = await HostAsync();

        var body = await JsonOf(await client.GetAsync("/paysignal/admin/api/setup"));

        var provider = body.GetProperty("providers")[0];
        provider.GetProperty("provider").GetString().Should().Be("fake");
        provider.GetProperty("settings")[0].GetProperty("status").GetString().Should().Be("problem");
        provider.GetProperty("settings")[0].GetProperty("items")[0].GetString().Should().Be("adjustment.updated");
        var destination = provider.GetProperty("destinations")[0];
        destination.GetProperty("usesThisSecret").GetBoolean().Should().BeTrue();
        destination.GetProperty("findings")[0].GetProperty("status").GetString().Should().Be("info");
    }

    [Fact]
    public async Task with_no_provider_that_can_check_itself_the_list_is_empty()
    {
        var (client, _) = await HostAsync(withCheck: false);

        var body = await JsonOf(await client.GetAsync("/paysignal/admin/api/setup"));

        body.GetProperty("providers").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task the_access_check_guards_the_setup_too()
    {
        var (client, check) = await HostAsync(allowed: false);

        (await client.GetAsync("/paysignal/admin/api/setup")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        check.Seen.Should().BeNull();
    }

    private sealed class RecordingCheck : IProviderSetupCheck
    {
        public SetupCheckContext? Seen { get; private set; }

        public string Provider => "fake";

        public Task<SetupReport> CheckAsync(SetupCheckContext context, CancellationToken cancellationToken = default)
        {
            Seen = context;
            return Task.FromResult(new SetupReport(
                Provider,
                [new SetupFinding("Events", SetupStatus.Problem, "Missing one:") { Items = ["adjustment.updated"] }],
                [new SetupDestination("dst_1", "Local", "https://example.test/paysignal/webhook/fake", true, false,
                    [new SetupFinding("Secret", SetupStatus.Info, "Fine.")])]));
        }
    }
}
