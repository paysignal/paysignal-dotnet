using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.AspNetCore;
using PaySignal.Log;

namespace PaySignal.Tests.AspNetCore;

/// <summary>The Pulse page's API: <c>GET {prefix}/admin/api/pulse</c>.</summary>
public class AdminPulseTests
{
    private const string Url = "/paysignal/admin/api/pulse";

    private static async Task<(HttpClient Client, IWebhookLog Log)> HostAsync(bool withLog = true, bool allowed = true)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddPaySignal(builder.Configuration).AddAdmin(options =>
        {
            options.AllowAccess(_ => ValueTask.FromResult(allowed));
            if (withLog)
                options.UseInMemoryLog();
        });

        var app = builder.Build();
        app.MapPaySignal("paysignal");
        await app.StartAsync();

        return (app.GetTestClient(), withLog ? app.Services.GetRequiredService<IWebhookLog>() : null!);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact]
    public async Task without_a_log_the_page_is_told_the_log_is_off()
    {
        var (client, _) = await HostAsync(withLog: false);

        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task the_access_check_guards_pulse_too()
    {
        var (client, _) = await HostAsync(allowed: false);

        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task an_empty_log_still_answers_with_fourteen_empty_days()
    {
        var (client, _) = await HostAsync();

        var body = await JsonOf(await client.GetAsync(Url));

        body.GetProperty("windowDays").GetInt32().Should().Be(14);
        body.GetProperty("days").GetArrayLength().Should().Be(14);
        body.GetProperty("lastDeliveryAt").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("lag").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task a_delivery_today_is_counted_on_todays_day_by_outcome_and_signal()
    {
        var (client, log) = await HostAsync();
        var now = DateTimeOffset.UtcNow;
        await log.WriteAsync(new WebhookLogEntry("e1", "paddle", now, DeliveryOutcome.Accepted)
        {
            Signal = "Purchased",
            OccurredAt = now.AddSeconds(-2),
        });

        var body = await JsonOf(await client.GetAsync(Url));

        var days = body.GetProperty("days");
        var today = days[days.GetArrayLength() - 1];
        today.GetProperty("total").GetInt32().Should().Be(1);
        today.GetProperty("byOutcome").GetProperty("accepted").GetInt32().Should().Be(1);
        today.GetProperty("bySignal").GetProperty("Purchased").GetInt32().Should().Be(1);
        body.GetProperty("lastDeliveryAt").ValueKind.Should().NotBe(JsonValueKind.Null);
        var lag = body.GetProperty("lag");
        lag.GetProperty("count").GetInt32().Should().Be(1);
        lag.GetProperty("medianSeconds").GetDouble().Should().BeApproximately(2, 0.001);
        lag.GetProperty("p95Seconds").GetDouble().Should().BeApproximately(2, 0.001);
    }
}
