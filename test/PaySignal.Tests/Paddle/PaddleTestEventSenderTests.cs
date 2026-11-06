using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using PaySignal.Paddle;
using PaySignal.Setup;
using PaySignal.Tests.Paddle.TestSupport;

namespace PaySignal.Tests.Paddle;

public class PaddleTestEventSenderTests
{
    private const string Secret = "pdl_ntfset_01local_secret";

    private static readonly SetupCheckContext Context = new("/paysignal/webhook/paddle", "my-local.codesense.dev");

    private static JsonObject Destination(string id = "ntfset_01local", string secret = Secret) => new()
    {
        ["id"] = id,
        ["description"] = $"Destination {id}",
        ["type"] = "url",
        ["destination"] = "https://my-local.codesense.dev/paysignal/webhook/paddle",
        ["endpoint_secret_key"] = secret,
    };

    private static string ListPage(params JsonObject[] items) => new JsonObject
    {
        ["data"] = new JsonArray(items.Select(i => (JsonNode)i).ToArray()),
        ["meta"] = new JsonObject { ["pagination"] = new JsonObject { ["has_more"] = false } },
    }.ToJsonString();

    private static string Single(JsonObject data) => new JsonObject { ["data"] = data }.ToJsonString();

    private static JsonObject RunEvent(string status, string eventId = "evt_1", int? responseCode = 200) => new()
    {
        ["id"] = "ntfsimevt_1",
        ["status"] = status,
        ["event_type"] = "transaction.completed",
        ["payload"] = new JsonObject { ["event_id"] = eventId },
        ["response"] = responseCode is null ? null : new JsonObject { ["status_code"] = responseCode },
    };

    private static PaddleTestEventSender Sender(RoutedPaddleHttp http, string secret = Secret) =>
        new(http, Options.Create(new PaddleOptions { ApiUrl = "https://sandbox-api.paddle.com", ApiKey = "pdl_sdbx_apikey", WebhookSecret = secret }),
            TimeProvider.System);

    [Fact]
    public void the_event_types_are_the_ones_paddle_maps()
    {
        var sender = Sender(new RoutedPaddleHttp());

        sender.EventTypes.Should().Equal(
            "transaction.completed", "subscription.updated", "subscription.canceled", "adjustment.created", "adjustment.updated");
    }

    [Fact]
    public async Task an_event_type_paddle_does_not_map_throws()
    {
        var sender = Sender(new RoutedPaddleHttp());

        var act = () => sender.SendAsync(Context, "transaction.paid");

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task without_a_key_nothing_is_asked_of_paddle()
    {
        var http = new RoutedPaddleHttp();
        var sender = new PaddleTestEventSender(http, Options.Create(new PaddleOptions { ApiKey = null }), TimeProvider.System);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeFalse();
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task with_no_destination_signing_this_apps_secret_nothing_is_simulated()
    {
        var http = new RoutedPaddleHttp().On("/notification-settings", HttpStatusCode.OK, ListPage());
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeFalse();
        result.Detail.Should().Contain("Fix Setup first");
    }

    [Fact]
    public async Task a_successful_run_reports_the_event_id_and_paddles_own_status()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsim_1" }))
            .On("/simulations/ntfsim_1/runs", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsimrun_1", ["status"] = "pending" }))
            .On("/simulations/ntfsim_1/runs/ntfsimrun_1/events", HttpStatusCode.OK, ListPage(RunEvent("success")));
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeTrue();
        result.EventId.Should().Be("evt_1");
        result.DeliveryStatus.Should().Be("success");
        result.Detail.Should().Contain("200");
    }

    [Fact]
    public async Task a_failed_delivery_is_still_ok_the_simulation_ran_it_just_did_not_arrive_cleanly()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsim_1" }))
            .On("/simulations/ntfsim_1/runs", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsimrun_1" }))
            .On("/simulations/ntfsim_1/runs/ntfsimrun_1/events", HttpStatusCode.OK, ListPage(RunEvent("failed", responseCode: 500)));
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeTrue();
        result.DeliveryStatus.Should().Be("failed");
        result.Detail.Should().Contain("500");
    }

    [Fact]
    public async Task the_run_is_polled_again_while_it_is_still_pending()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsim_1" }))
            .On("/simulations/ntfsim_1/runs", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsimrun_1" }))
            .On("/simulations/ntfsim_1/runs/ntfsimrun_1/events", HttpStatusCode.OK, ListPage(RunEvent("pending")))
            .On("/simulations/ntfsim_1/runs/ntfsimrun_1/events", HttpStatusCode.OK, ListPage(RunEvent("pending")))
            .On("/simulations/ntfsim_1/runs/ntfsimrun_1/events", HttpStatusCode.OK, ListPage(RunEvent("success")));
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeTrue();
        result.DeliveryStatus.Should().Be("success");
        http.Requests.Count(r => r.Path.StartsWith("/simulations/ntfsim_1/runs/ntfsimrun_1/events", StringComparison.Ordinal)).Should().Be(3);
    }

    [Fact]
    public async Task simulations_unreachable_is_a_result_not_an_exception()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Forbidden, """{"error":{"code":"forbidden"}}""");
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeFalse();
        result.Detail.Should().Contain("notification_simulation.write");
    }

    [Fact]
    public async Task paddle_unreachable_before_anything_is_sent_is_a_result_not_an_exception()
    {
        var http = new RoutedPaddleHttp()
            .Fail("/notification-settings", new HttpRequestException("Connection refused"));
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeFalse();
        result.Detail.Should().StartWith("Could not reach Paddle");
    }

    [Fact]
    public async Task paddle_unreachable_while_running_it_says_it_may_have_been_sent()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsim_1" }))
            .Fail("/simulations/ntfsim_1/runs", new HttpRequestException("Connection reset"));
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        result.Ok.Should().BeFalse();
        result.Detail.Should().Contain("Could not reach Paddle").And.Contain("check Deliveries before sending another");
    }

    public static TheoryData<Exception> PollingFailures => new()
    {
        new HttpRequestException("Connection reset"),
        new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."),
    };

    [Theory]
    [MemberData(nameof(PollingFailures))]
    public async Task a_network_failure_while_polling_is_a_result_saying_it_was_sent(Exception failure)
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsim_1" }))
            .On("/simulations/ntfsim_1/runs", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsimrun_1" }))
            .On("/simulations/ntfsim_1/runs/ntfsimrun_1/events", HttpStatusCode.OK, ListPage(RunEvent("pending")))
            .Fail("/simulations/ntfsim_1/runs/ntfsimrun_1/events", failure);
        var sender = Sender(http);

        var result = await sender.SendAsync(Context, "transaction.completed");

        // Paddle ran it already: it was sent, and a retry would send a second one.
        result.Ok.Should().BeTrue();
        result.DeliveryStatus.Should().Be("unknown");
        result.Detail.Should().StartWith("Sent, but its result could not be read").And.Contain("rather than sending another");
    }

    [Fact]
    public async Task the_requests_own_cancellation_is_not_a_result()
    {
        using var cancel = new CancellationTokenSource();
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsim_1" }))
            .On("/simulations/ntfsim_1/runs", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsimrun_1" }))
            .Fail("/simulations/ntfsim_1/runs/ntfsimrun_1/events", new TaskCanceledException());
        var sender = Sender(http);
        cancel.Cancel();

        var act = () => sender.SendAsync(Context, "transaction.completed", cancel.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task no_secret_or_key_ever_appears_in_the_test_event_name()
    {
        var http = new RoutedPaddleHttp()
            .On("/notification-settings", HttpStatusCode.OK, ListPage(Destination()))
            .On("/simulations", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsim_1" }))
            .On("/simulations/ntfsim_1/runs", HttpStatusCode.Created, Single(new JsonObject { ["id"] = "ntfsimrun_1" }))
            .On("/simulations/ntfsim_1/runs/ntfsimrun_1/events", HttpStatusCode.OK, ListPage(RunEvent("success")));
        var sender = Sender(http);

        await sender.SendAsync(Context, "transaction.completed");

        var create = http.Requests.Single(r => r.Path == "/simulations");
        create.Body.Should().NotContain(Secret).And.NotContain("pdl_sdbx_apikey");
    }
}
