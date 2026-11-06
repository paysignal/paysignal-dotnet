using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.AspNetCore;
using PaySignal.Log;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.AspNetCore;

/// <summary>The Deliveries page's API: <c>GET {prefix}/admin/api/deliveries</c>.</summary>
public class AdminDeliveriesTests
{
    private const string Url = "/paysignal/admin/api/deliveries";

    private static readonly DateTimeOffset Now = new(2026, 9, 28, 12, 0, 0, TimeSpan.Zero);

    private static async Task<(HttpClient Client, IWebhookLog Log)> HostAsync(
        Action<AdminOptions>? admin = null, Action<IServiceCollection>? services = null, params string[] providers)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        services?.Invoke(builder.Services);
        builder.Services.AddPaySignal(builder.Configuration)
            .WithProviders([.. (providers.Length == 0 ? ["paddle"] : providers).Select(name => new FakePaymentProvider(name))])
            .AddAdmin(options =>
            {
                options.AllowAccess(_ => ValueTask.FromResult(true)).UseInMemoryLog();
                admin?.Invoke(options);
            });

        var app = builder.Build();
        app.MapPaySignal();
        await app.StartAsync();

        return (app.GetTestClient(), app.Services.GetRequiredService<IWebhookLog>());
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static WebhookLogEntry Entry(string id, int minutesAgo) =>
        new(id, "paddle", Now.AddMinutes(-minutesAgo), DeliveryOutcome.Accepted);

    private static IEnumerable<string?> IdsOf(JsonElement body) =>
        body.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("id").GetString());

    [Fact]
    public async Task the_log_is_listed_newest_first_with_every_field_the_page_shows()
    {
        var (client, log) = await HostAsync();
        await log.WriteAsync(Entry("older", 10));
        await log.WriteAsync(new WebhookLogEntry("newer", "paddle", Now, DeliveryOutcome.HandlerFailed)
        {
            EventId = "evt_1",
            EventType = "transaction.completed",
            OccurredAt = Now.AddSeconds(-3),
            Signal = "Purchased",
            Refs = new PaymentRefs("txn_1", "sub_1", "ctm_1"),
            Handlers = [new HandlerOutcome("GrantLicense", false, "TimeoutException")],
            Links = [new DeliveryLink("license", "L-1")],
        });

        var body = await JsonOf(await client.GetAsync(Url));

        IdsOf(body).Should().Equal("newer", "older");
        var newer = body.GetProperty("entries")[0];
        newer.GetProperty("outcome").GetString().Should().Be("handler-failed");
        newer.GetProperty("eventType").GetString().Should().Be("transaction.completed");
        newer.GetProperty("refs").GetProperty("subscriptionId").GetString().Should().Be("sub_1");
        newer.GetProperty("handlers")[0].GetProperty("error").GetString().Should().Be("TimeoutException");
        newer.GetProperty("links")[0].GetProperty("type").GetString().Should().Be("license");
        body.GetProperty("next").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task a_page_holds_25_and_the_next_one_follows_from_its_cursor()
    {
        var (client, log) = await HostAsync();
        for (var i = 0; i < 30; i++)
            await log.WriteAsync(Entry($"e{i:D2}", i));

        var first = await JsonOf(await client.GetAsync(Url));
        var cursor = first.GetProperty("next").GetString();
        var second = await JsonOf(await client.GetAsync($"{Url}?cursor={Uri.EscapeDataString(cursor!)}"));

        IdsOf(first).Should().HaveCount(25);
        IdsOf(second).Should().Equal(Enumerable.Range(25, 5).Select(i => $"e{i:D2}"));
    }

    [Theory]
    [InlineData("subscription=sub_1")]
    [InlineData("transaction=txn_1")]
    [InlineData("customer=ctm_1")]
    [InlineData("event=evt_1")]
    [InlineData("linkType=license")]
    [InlineData("linkType=license&linkId=L-1")]
    public async Task a_filter_lists_only_what_it_names(string query)
    {
        var (client, log) = await HostAsync();
        await log.WriteAsync(Entry("match", 0) with
        {
            EventId = "evt_1",
            Refs = new PaymentRefs("txn_1", "sub_1", "ctm_1"),
            Links = [new DeliveryLink("license", "L-1")],
        });
        await log.WriteAsync(Entry("other", 1) with
        {
            EventId = "evt_2",
            Refs = new PaymentRefs("txn_2", "sub_2", "ctm_2"),
            Links = [new DeliveryLink("account", "A-2")],
        });

        IdsOf(await JsonOf(await client.GetAsync($"{Url}?{query}"))).Should().Equal("match");
    }

    [Theory]
    [InlineData("provider=paddle&event=evt_1", "match")]
    [InlineData("provider=Paddle&event=evt_1", "match")]
    [InlineData("provider=stripe&event=evt_1", "stripe")]
    [InlineData("event=evt_1", "match")]
    public async Task an_id_is_read_under_its_provider_or_the_default_one(string query, string expected)
    {
        var (client, log) = await HostAsync(providers: ["paddle", "stripe"], services: services =>
            services.Configure<PaySignalOptions>(options => options.Provider = "paddle"));
        await log.WriteAsync(Entry("match", 0) with { EventId = "evt_1" });
        await log.WriteAsync(Entry("stripe", 1) with { EventId = "evt_1", Provider = "stripe" });

        IdsOf(await JsonOf(await client.GetAsync($"{Url}?{query}"))).Should().Equal(expected);
    }

    [Fact]
    public async Task a_provider_alone_lists_its_deliveries_only()
    {
        var (client, log) = await HostAsync();
        await log.WriteAsync(Entry("paddle", 0));
        await log.WriteAsync(Entry("junk", 1) with { Provider = "anything", Outcome = DeliveryOutcome.UnknownProvider });

        IdsOf(await JsonOf(await client.GetAsync($"{Url}?provider=paddle"))).Should().Equal("paddle");
    }

    [Fact]
    public async Task an_id_with_no_provider_named_and_several_to_choose_from_is_refused()
    {
        var (client, _) = await HostAsync(providers: ["paddle", "stripe"]);

        var response = await client.GetAsync($"{Url}?event=evt_1");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("status").GetString().Should().Be("bad_filter");
    }

    [Fact]
    public async Task a_blank_filter_is_no_filter()
    {
        var (client, log) = await HostAsync();
        await log.WriteAsync(Entry("e1", 0));

        IdsOf(await JsonOf(await client.GetAsync($"{Url}?subscription=%20"))).Should().Equal("e1");
    }

    [Theory]
    [InlineData("subscription=sub_1&transaction=txn_1")]
    [InlineData("linkType=license&event=evt_1")]
    [InlineData("linkType=license&provider=paddle")]
    [InlineData("linkId=L-1")]
    [InlineData("linkType=License")]
    [InlineData("event=evt%0A1")]
    public async Task a_filter_that_cannot_be_answered_by_one_key_is_refused(string query)
    {
        var (client, _) = await HostAsync();

        var response = await client.GetAsync($"{Url}?{query}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("status").GetString().Should().Be("bad_filter");
    }

    [Fact]
    public async Task an_id_too_long_to_be_one_is_refused()
    {
        var (client, _) = await HostAsync();

        var response = await client.GetAsync($"{Url}?transaction={new string('x', 201)}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task a_cursor_the_log_did_not_hand_out_is_refused()
    {
        var (client, _) = await HostAsync();

        var response = await client.GetAsync($"{Url}?cursor=not-a-cursor");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonOf(response)).GetProperty("status").GetString().Should().Be("bad_cursor");
    }

    [Fact]
    public async Task a_link_carries_the_apps_page_for_it_with_the_id_escaped()
    {
        var (client, log) = await HostAsync(admin => admin.LinkTo("license", "/admin/licenses/{id}"));
        await log.WriteAsync(Entry("e1", 0) with
        {
            Links = [new DeliveryLink("license", "L 1/2"), new DeliveryLink("account", "A-1")],
        });

        var links = (await JsonOf(await client.GetAsync(Url))).GetProperty("entries")[0].GetProperty("links");

        links[0].GetProperty("url").GetString().Should().Be("/admin/licenses/L%201%2F2");
        links[1].GetProperty("url").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task without_a_log_the_page_is_told_the_log_is_off()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddPaySignal(builder.Configuration)
            .AddAdmin(admin => admin.AllowAccess(_ => ValueTask.FromResult(true)));
        var app = builder.Build();
        app.MapPaySignal();
        await app.StartAsync();

        var response = await app.GetTestClient().GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await JsonOf(response)).GetProperty("status").GetString().Should().Be("log_off");
    }

    [Fact]
    public async Task the_access_check_guards_the_log_too()
    {
        var (client, _) = await HostAsync(admin => admin.AllowAccess(_ => ValueTask.FromResult(false)));

        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task the_apps_own_json_settings_do_not_change_what_the_page_reads()
    {
        var (client, log) = await HostAsync(services: services =>
            services.Configure<JsonOptions>(options => options.SerializerOptions.PropertyNamingPolicy = null));
        await log.WriteAsync(Entry("e1", 0) with { Outcome = DeliveryOutcome.UnknownProvider });

        var entry = (await JsonOf(await client.GetAsync(Url))).GetProperty("entries")[0];

        entry.GetProperty("id").GetString().Should().Be("e1");
        entry.GetProperty("outcome").GetString().Should().Be("unknown-provider");
    }
}
