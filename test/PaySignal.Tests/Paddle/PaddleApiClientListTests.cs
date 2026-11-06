using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using PaySignal.Paddle;
using PaySignal.Tests.Paddle.TestSupport;

namespace PaySignal.Tests.Paddle;

/// <summary>How <see cref="PaddleApiClient.ListAsync"/> pages, and how it says a list was cut short.</summary>
public class PaddleApiClientListTests
{
    private static PaddleApiClient Client(RoutedPaddleHttp http) =>
        new(http, Options.Create(new PaddleOptions { ApiUrl = "https://sandbox-api.paddle.com", ApiKey = "pdl_sdbx_apikey" }));

    private static string PageOf(bool hasMore, params JsonObject[] items) => new JsonObject
    {
        ["data"] = new JsonArray(items.Select(i => (JsonNode)i).ToArray()),
        ["meta"] = new JsonObject { ["pagination"] = new JsonObject { ["has_more"] = hasMore } },
    }.ToJsonString();

    private static Task<PaddleList> ListAsync(RoutedPaddleHttp http, string path) =>
        Client(http).ListAsync(path, "list things", "thing.read", CancellationToken.None);

    [Fact]
    public async Task a_list_that_ends_is_complete()
    {
        var http = new RoutedPaddleHttp()
            .On("/notifications", HttpStatusCode.OK, PageOf(true, new JsonObject { ["id"] = "ntf_1" }))
            .On("/notifications", HttpStatusCode.OK, PageOf(false, new JsonObject { ["id"] = "ntf_2" }));

        var list = await ListAsync(http, "/notifications");

        list.Items.Should().HaveCount(2);
        list.Truncated.Should().BeFalse();
        http.Requests[1].Path.Should().Contain("after=ntf_1");
    }

    [Fact]
    public async Task events_page_by_their_event_id()
    {
        var http = new RoutedPaddleHttp()
            .On("/events", HttpStatusCode.OK, PageOf(true, new JsonObject { ["event_id"] = "evt_1" }))
            .On("/events", HttpStatusCode.OK, PageOf(false, new JsonObject { ["event_id"] = "evt_2" }));

        var list = await ListAsync(http, "/events");

        list.Items.Should().HaveCount(2);
        http.Requests[1].Path.Should().Contain("after=evt_1");
    }

    [Fact]
    public async Task a_list_still_going_at_the_page_cap_is_truncated()
    {
        var http = new RoutedPaddleHttp();
        for (var page = 0; page < PaddleApiClient.MaxListPages; page++)
            http.On("/notifications", HttpStatusCode.OK, PageOf(true, new JsonObject { ["id"] = $"ntf_{page}" }));

        var list = await ListAsync(http, "/notifications");

        list.Items.Should().HaveCount(PaddleApiClient.MaxListPages);
        list.Truncated.Should().BeTrue();
        http.Requests.Should().HaveCount(PaddleApiClient.MaxListPages);
    }

    [Fact]
    public async Task more_with_no_id_to_ask_for_it_by_is_truncated_not_complete()
    {
        var http = new RoutedPaddleHttp()
            .On("/things", HttpStatusCode.OK, PageOf(true, new JsonObject { ["name"] = "no id" }));

        var list = await ListAsync(http, "/things");

        list.Truncated.Should().BeTrue();
    }
}
