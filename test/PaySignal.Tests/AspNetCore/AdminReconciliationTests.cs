using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.AspNetCore;
using PaySignal.Log;
using PaySignal.Reconciliation;
using PaySignal.Setup;

namespace PaySignal.Tests.AspNetCore;

/// <summary>The Reconciliation page's API: <c>GET {prefix}/admin/api/reconciliation</c>.</summary>
public class AdminReconciliationTests
{
    private const string Url = "/paysignal/admin/api/reconciliation";

    private static async Task<(HttpClient Client, RecordingCheck Check)> HostAsync(
        bool withLog = true, bool withCheck = true, bool allowed = true)
    {
        var check = new RecordingCheck();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        if (withCheck)
            builder.Services.AddSingleton<IProviderReconciliationCheck>(check);
        builder.Services.AddPaySignal(builder.Configuration).AddAdmin(options =>
        {
            options.AllowAccess(_ => ValueTask.FromResult(allowed));
            if (withLog)
                options.UseInMemoryLog();
        });

        var app = builder.Build();
        app.MapPaySignal("paysignal");
        await app.StartAsync();

        return (app.GetTestClient(), check);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact]
    public async Task without_a_log_the_page_is_told_the_log_is_off_and_no_check_runs()
    {
        var (client, check) = await HostAsync(withLog: false);

        var response = await client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        check.Seen.Should().BeNull();
    }

    [Fact]
    public async Task each_check_is_run_against_the_webhook_path_this_app_answers_at()
    {
        var (client, check) = await HostAsync();

        await client.GetAsync(Url);

        check.Seen.Should().Be(new SetupCheckContext("/paysignal/webhook/fake", "localhost"));
    }

    [Fact]
    public async Task the_report_reaches_the_page_in_its_own_json()
    {
        var (client, _) = await HostAsync();

        var body = await JsonOf(await client.GetAsync(Url));

        var provider = body.GetProperty("providers")[0];
        provider.GetProperty("provider").GetString().Should().Be("fake");
        provider.GetProperty("findings")[0].GetProperty("status").GetString().Should().Be("ok");
        var flag = provider.GetProperty("flags")[0];
        flag.GetProperty("kind").GetString().Should().Be("delivered-not-logged");
        flag.GetProperty("eventId").GetString().Should().Be("evt_1");
    }

    [Fact]
    public async Task with_no_provider_that_can_reconcile_the_list_is_empty()
    {
        var (client, _) = await HostAsync(withCheck: false);

        var body = await JsonOf(await client.GetAsync(Url));

        body.GetProperty("providers").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task the_access_check_guards_reconciliation_too()
    {
        var (client, check) = await HostAsync(allowed: false);

        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        check.Seen.Should().BeNull();
    }

    private sealed class RecordingCheck : IProviderReconciliationCheck
    {
        public SetupCheckContext? Seen { get; private set; }

        public string Provider => "fake";

        public Task<ReconciliationReport> CheckAsync(SetupCheckContext context, IWebhookLogReader log, CancellationToken cancellationToken = default)
        {
            Seen = context;
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(new ReconciliationReport(
                Provider,
                now.AddDays(-7),
                now,
                [new SetupFinding("This app's destination", SetupStatus.Ok, "Checked the last 7 days.")],
                [new ReconciliationFlag(ReconciliationFlagKind.DeliveredNotLogged, now.AddHours(-1), "evt_1", "transaction.completed", "Went elsewhere.")]));
        }
    }
}
