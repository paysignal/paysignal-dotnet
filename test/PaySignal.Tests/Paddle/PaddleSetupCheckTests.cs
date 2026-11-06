using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using PaySignal.Paddle;
using PaySignal.Setup;

namespace PaySignal.Tests.Paddle;

public class PaddleSetupCheckTests
{
    private const string Secret = "pdl_ntfset_01local_secret";
    private const string OtherSecret = "pdl_ntfset_01pre_secret";
    private const string SandboxKey = "pdl_sdbx_apikey_01abc";
    private const string SigningKey = "checkout_signing_key_01abc";

    private static readonly SetupCheckContext Context = new("/paysignal/webhook/paddle", "my-local.codesense.dev");

    private static readonly string[] Mapped =
        ["transaction.completed", "subscription.updated", "subscription.canceled", "adjustment.created", "adjustment.updated"];

    private static JsonObject Destination(
        string id = "ntfset_01local",
        string url = "https://my-local.codesense.dev/paysignal/webhook/paddle",
        string secret = Secret,
        bool active = true,
        string traffic = "platform",
        int apiVersion = 1,
        string type = "url",
        IEnumerable<string>? events = null) => new()
        {
            ["id"] = id,
            ["description"] = $"Destination {id}",
            ["type"] = type,
            ["destination"] = url,
            ["active"] = active,
            ["api_version"] = apiVersion,
            ["traffic_source"] = traffic,
            ["endpoint_secret_key"] = secret,
            ["subscribed_events"] = new JsonArray((events ?? Mapped).Select(name => (JsonNode)new JsonObject { ["name"] = name }).ToArray()),
        };

    private static string Page(bool hasMore, params JsonObject[] destinations) => new JsonObject
    {
        ["data"] = new JsonArray(destinations.Select(d => (JsonNode)d).ToArray()),
        ["meta"] = new JsonObject { ["pagination"] = new JsonObject { ["has_more"] = hasMore } },
    }.ToJsonString();

    private static (PaddleSetupCheck Check, ScriptedHttp Http) Check(
        Action<PaddleOptions>? configure = null, params (HttpStatusCode Status, string Body)[] replies)
    {
        var options = new PaddleOptions
        {
            ApiUrl = "https://sandbox-api.paddle.com",
            ApiKey = SandboxKey,
            WebhookSecret = Secret,
            CheckoutSigningKey = SigningKey,
        };
        configure?.Invoke(options);
        var http = new ScriptedHttp(options.ApiUrl, replies);
        return (new PaddleSetupCheck(http, Options.Create(options)), http);
    }

    private static Task<SetupReport> RunAsync(params JsonObject[] destinations) =>
        Check(replies: (HttpStatusCode.OK, Page(false, destinations))).Check.CheckAsync(Context);

    private static SetupFinding Setting(SetupReport report, string title) =>
        report.Settings.Should().ContainSingle(f => f.Title == title).Subject;

    private static SetupFinding Finding(SetupDestination destination, string title) =>
        destination.Findings.Should().ContainSingle(f => f.Title == title).Subject;

    // ── This app's settings ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task without_a_key_nothing_is_asked_of_paddle_and_the_key_is_the_problem()
    {
        var (check, http) = Check(options => options.ApiKey = null);

        var report = await check.CheckAsync(Context);

        Setting(report, "API key").Status.Should().Be(SetupStatus.Problem);
        report.Destinations.Should().BeEmpty();
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task a_sandbox_key_against_the_live_api_is_a_problem()
    {
        var (check, _) = Check(options => options.ApiUrl = "https://api.paddle.com", (HttpStatusCode.OK, Page(false, Destination())));

        var finding = Setting(await check.CheckAsync(Context), "Environment");

        finding.Status.Should().Be(SetupStatus.Problem);
        finding.Detail.Should().Be("The ApiKey is a sandbox key, but ApiUrl is not the sandbox API: every call is refused.");
    }

    [Fact]
    public async Task a_matching_key_and_api_say_which_environment()
    {
        Setting(await RunAsync(Destination()), "Environment").Detail.Should().Be("ApiUrl calls sandbox-api.paddle.com: the sandbox.");
    }

    [Fact]
    public async Task a_missing_webhook_secret_is_a_problem()
    {
        var (check, _) = Check(options => options.WebhookSecret = null, (HttpStatusCode.OK, Page(false, Destination())));

        var report = await check.CheckAsync(Context);

        Setting(report, "Webhook secret").Status.Should().Be(SetupStatus.Problem);
        Finding(report.Destinations.Single(), "Secret").Status.Should().Be(SetupStatus.Problem);
    }

    [Fact]
    public async Task a_missing_checkout_signing_key_is_a_problem_since_no_checkout_can_start_and_no_purchase_is_raised()
    {
        var (check, _) = Check(options => options.CheckoutSigningKey = null, (HttpStatusCode.OK, Page(false, Destination())));

        var finding = Setting(await check.CheckAsync(Context), "Checkout signing key");

        finding.Status.Should().Be(SetupStatus.Problem);
        finding.Detail.Should().Contain("CheckoutSigningKey is not set");
    }

    [Fact]
    public async Task a_checkout_signing_key_that_is_set_is_ok()
    {
        Setting(await RunAsync(Destination()), "Checkout signing key").Status.Should().Be(SetupStatus.Ok);
    }

    [Fact]
    public async Task a_key_that_may_not_list_destinations_names_the_permission_it_needs()
    {
        var (check, _) = Check(replies: (HttpStatusCode.Forbidden, """{"error":{"code":"forbidden"}}"""));

        var finding = Setting(await check.CheckAsync(Context), "Destinations");

        finding.Status.Should().Be(SetupStatus.Problem);
        finding.Detail.Should().Contain("notification_setting.read");
    }

    [Fact]
    public async Task paddle_out_of_reach_is_a_finding_not_an_exception()
    {
        var (check, _) = Check(replies: (HttpStatusCode.OK, "throw"));

        var finding = Setting(await check.CheckAsync(Context), "Destinations");

        finding.Status.Should().Be(SetupStatus.Problem);
        finding.Detail.Should().StartWith("Could not reach Paddle");
    }

    // ── Finding this app's destinations ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task no_destination_at_the_webhook_path_is_a_problem_that_lists_where_the_others_point()
    {
        var report = await RunAsync(
            Destination(url: "https://my-local.codesense.dev/paysignal/webhooks/paddle"),
            Destination(id: "ntfset_01email", url: "ops@example.com", type: "email"));

        var finding = Setting(report, "Destinations");
        finding.Status.Should().Be(SetupStatus.Problem);
        finding.Items.Should().Equal("https://my-local.codesense.dev/paysignal/webhooks/paddle");
        report.Destinations.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://my-pre.codesense.dev/paysignal/webhook/paddle")]
    [InlineData("https://my-local.codesense.dev/PaySignal/Webhook/Paddle/")]
    public async Task a_destination_is_matched_by_its_path_whatever_its_host(string url)
    {
        (await RunAsync(Destination(url: url))).Destinations.Should().ContainSingle();
    }

    [Theory]
    [InlineData("https://abc123.execute-api.eu-west-1.amazonaws.com/prod/paysignal/webhook/paddle")]
    [InlineData("https://my-local.codesense.dev/api/paysignal/webhook/paddle/")]
    public async Task a_destination_behind_a_gateway_that_strips_a_prefix_is_matched(string url)
    {
        // Paddle calls the full path; the gateway passes the app only what follows its prefix.
        var report = await RunAsync(Destination(url: url));

        report.Destinations.Should().ContainSingle();
        Setting(report, "Destinations").Status.Should().Be(SetupStatus.Ok);
    }

    [Fact]
    public async Task a_path_that_only_ends_in_the_same_letters_is_not_matched()
    {
        var report = await RunAsync(Destination(url: "https://my-local.codesense.dev/x-paysignal/webhook/paddle"));

        report.Destinations.Should().BeEmpty();
    }

    [Fact]
    public async Task a_healthy_destination_is_ok_on_every_count()
    {
        var report = await RunAsync(Destination());

        report.Settings.Should().OnlyContain(f => f.Status == SetupStatus.Ok);
        var destination = report.Destinations.Should().ContainSingle().Subject;
        destination.UsesThisSecret.Should().BeTrue();
        destination.AtThisHost.Should().BeTrue();
        destination.Findings.Should().OnlyContain(f => f.Status == SetupStatus.Ok);
        destination.Findings.Select(f => f.Title).Should().Equal("Active", "Traffic", "Events", "API version", "Secret");
    }

    [Fact]
    public async Task the_events_a_destination_is_missing_are_listed_as_a_problem()
    {
        var destination = (await RunAsync(Destination(events: ["transaction.completed", "subscription.updated"]))).Destinations.Single();

        var events = Finding(destination, "Events");
        events.Status.Should().Be(SetupStatus.Problem);
        events.Items.Should().Equal("subscription.canceled", "adjustment.created", "adjustment.updated");
    }

    [Fact]
    public async Task events_paysignal_does_not_map_are_listed_but_are_no_problem()
    {
        var destination = (await RunAsync(Destination(events: [.. Mapped, "transaction.paid", "customer.created"]))).Destinations.Single();

        Finding(destination, "Events").Status.Should().Be(SetupStatus.Ok);
        var other = Finding(destination, "Other events");
        other.Status.Should().Be(SetupStatus.Info);
        other.Items.Should().Equal("customer.created", "transaction.paid");
    }

    [Fact]
    public async Task an_inactive_destination_is_a_problem()
    {
        var destination = (await RunAsync(Destination(active: false))).Destinations.Single();

        Finding(destination, "Active").Status.Should().Be(SetupStatus.Problem);
    }

    [Theory]
    [InlineData("platform", SetupStatus.Ok)]
    [InlineData("all", SetupStatus.Ok)]
    [InlineData("simulation", SetupStatus.Problem)]
    public async Task only_a_destination_that_receives_real_events_can_deliver_a_payment(string traffic, SetupStatus status)
    {
        var destination = (await RunAsync(Destination(traffic: traffic))).Destinations.Single();

        Finding(destination, "Traffic").Status.Should().Be(status);
    }

    [Fact]
    public async Task a_payload_version_paysignal_does_not_read_is_a_warning()
    {
        var destination = (await RunAsync(Destination(apiVersion: 2))).Destinations.Single();

        Finding(destination, "API version").Status.Should().Be(SetupStatus.Warning);
    }

    [Fact]
    public async Task this_apps_destination_is_the_one_with_its_secret_and_comes_first()
    {
        var report = await RunAsync(
            Destination(id: "ntfset_01pre", url: "https://my-pre.codesense.dev/paysignal/webhook/paddle", secret: OtherSecret),
            Destination(id: "ntfset_01local"));

        report.Destinations.Select(d => d.Id).Should().Equal("ntfset_01local", "ntfset_01pre");
        Setting(report, "This app's destination").Status.Should().Be(SetupStatus.Ok);

        var pre = report.Destinations[1];
        pre.UsesThisSecret.Should().BeFalse();
        pre.AtThisHost.Should().BeFalse();
        Finding(pre, "Secret").Status.Should().Be(SetupStatus.Info);
    }

    [Fact]
    public async Task when_no_destination_has_this_apps_secret_every_delivery_is_rejected()
    {
        var report = await RunAsync(Destination(secret: OtherSecret));

        Setting(report, "This app's destination").Status.Should().Be(SetupStatus.Problem);
        Finding(report.Destinations.Single(), "Secret").Status.Should().Be(SetupStatus.Problem);
    }

    [Fact]
    public async Task this_apps_destination_with_a_problem_of_its_own_is_not_called_ok()
    {
        var report = await RunAsync(Destination(active: false));

        Setting(report, "This app's destination").Status.Should().Be(SetupStatus.Problem);
    }

    [Fact]
    public async Task no_secret_ever_appears_in_the_report()
    {
        var report = await RunAsync(
            Destination(),
            Destination(id: "ntfset_01pre", url: "https://my-pre.codesense.dev/paysignal/webhook/paddle", secret: OtherSecret));

        var json = JsonSerializer.Serialize(report);

        json.Should().NotContain(Secret).And.NotContain(OtherSecret).And.NotContain(SandboxKey).And.NotContain(SigningKey);
    }

    // ── Paging ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task every_page_of_destinations_is_read_by_the_last_id_never_by_paddles_next_link()
    {
        var (check, http) = Check(replies:
        [
            (HttpStatusCode.OK, Page(true, Destination(id: "ntfset_01a", url: "https://a.example/other"))),
            (HttpStatusCode.OK, Page(false, Destination(id: "ntfset_01b"))),
        ]);

        var report = await check.CheckAsync(Context);

        http.Requests.Should().Equal(
            "/notification-settings?per_page=200",
            "/notification-settings?per_page=200&after=ntfset_01a");
        report.Destinations.Should().ContainSingle().Which.Id.Should().Be("ntfset_01b");
    }

    /// <summary>Answers each request with the next scripted reply; a body of "throw" fails the request as if Paddle were unreachable.</summary>
    private sealed class ScriptedHttp(string baseAddress, (HttpStatusCode Status, string Body)[] replies)
        : HttpMessageHandler, IHttpClientFactory
    {
        private int _next;

        public List<string> Requests { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri(baseAddress) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);
            var (status, body) = replies[Math.Min(_next++, replies.Length - 1)];

            if (body == "throw")
                throw new HttpRequestException("No such host is known. (sandbox-api.paddle.com:443)");

            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
