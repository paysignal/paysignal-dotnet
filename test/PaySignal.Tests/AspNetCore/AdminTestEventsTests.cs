using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.AspNetCore;
using PaySignal.Setup;
using PaySignal.TestEvents;

namespace PaySignal.Tests.AspNetCore;

/// <summary>Send test event's API: <c>GET/POST {prefix}/admin/api/test-events</c>.</summary>
public class AdminTestEventsTests
{
    private const string ListUrl = "/paysignal/admin/api/test-events";

    private static async Task<(HttpClient Client, RecordingSender Sender)> HostAsync(bool withSender = true, bool allowed = true)
    {
        var sender = new RecordingSender();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        if (withSender)
            builder.Services.AddSingleton<IProviderTestEventSender>(sender);
        builder.Services.AddPaySignal(builder.Configuration)
            .AddAdmin(options => options.AllowAccess(_ => ValueTask.FromResult(allowed)));

        var app = builder.Build();
        app.MapPaySignal("paysignal");
        await app.StartAsync();

        return (app.GetTestClient(), sender);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact]
    public async Task the_list_names_each_providers_event_types()
    {
        var (client, _) = await HostAsync();

        var body = await JsonOf(await client.GetAsync(ListUrl));

        var provider = body.GetProperty("providers")[0];
        provider.GetProperty("provider").GetString().Should().Be("fake");
        provider.GetProperty("eventTypes")[0].GetString().Should().Be("fake.happened");
    }

    [Fact]
    public async Task with_no_sender_registered_the_list_is_empty()
    {
        var (client, _) = await HostAsync(withSender: false);

        var body = await JsonOf(await client.GetAsync(ListUrl));

        body.GetProperty("providers").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task sending_one_reaches_the_provider_with_the_webhook_path_and_event_type()
    {
        var (client, sender) = await HostAsync();

        var response = await client.PostAsJsonAsync(ListUrl, new { provider = "fake", eventType = "fake.happened" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        sender.Seen.Should().Be(("/paysignal/webhook/fake", "fake.happened"));
        var body = await JsonOf(response);
        body.GetProperty("ok").GetBoolean().Should().BeTrue();
        body.GetProperty("eventId").GetString().Should().Be("evt_test");
    }

    [Fact]
    public async Task an_unknown_provider_is_a_404()
    {
        var (client, _) = await HostAsync();

        var response = await client.PostAsJsonAsync(ListUrl, new { provider = "stripe", eventType = "fake.happened" });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task an_event_type_the_provider_does_not_map_is_a_bad_request()
    {
        var (client, sender) = await HostAsync();

        var response = await client.PostAsJsonAsync(ListUrl, new { provider = "fake", eventType = "not.mapped" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        sender.Seen.Should().BeNull();
    }

    [Fact]
    public async Task a_missing_field_is_a_bad_request()
    {
        var (client, _) = await HostAsync();

        var response = await client.PostAsJsonAsync(ListUrl, new { provider = "fake" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task the_access_check_guards_test_events_too()
    {
        var (client, sender) = await HostAsync(allowed: false);

        (await client.GetAsync(ListUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.PostAsJsonAsync(ListUrl, new { provider = "fake", eventType = "fake.happened" }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        sender.Seen.Should().BeNull();
    }

    private sealed class RecordingSender : IProviderTestEventSender
    {
        public (string WebhookPath, string EventType)? Seen { get; private set; }

        public string Provider => "fake";

        public IReadOnlyList<string> EventTypes => ["fake.happened"];

        public Task<TestEventResult> SendAsync(SetupCheckContext context, string eventType, CancellationToken cancellationToken = default)
        {
            Seen = (context.WebhookPath, eventType);
            return Task.FromResult(new TestEventResult(true, "Sent.", "evt_test", "success"));
        }
    }
}
