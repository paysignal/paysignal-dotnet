using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Stripe;
using PaySignal.Tests.Stripe.TestSupport;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.Stripe;

/// <summary>
/// Real Stripe payloads, recorded in a test-mode sandbox and scrubbed: each gives the outcome written beside it. They
/// record what the provider does today, so a change to what an event raises changes the file beside it too. A webhook
/// that needs API reads gets the recorded replies its <c>.reads.json</c> names, in that order, and makes no other call.
/// The cases and how each was made are in <c>test/fixtures/stripe/README.md</c>.
/// </summary>
public class StripeFixtureTests
{
    private const string WebhookFolder = "stripe/webhook";
    private const string ReadFolder = "stripe/api";
    private const string ReadsSuffix = ".reads.json";

    // The reads that are a Checkout Session, which a purchase lookup reads too: each has its lookup beside it.
    private const string SessionReadPrefix = "get-checkout-session-";

    public static TheoryData<string> Webhooks => new(Fixtures.Payloads(WebhookFolder));

    public static TheoryData<string> SessionReads => new(Fixtures.Payloads(ReadFolder).Where(name => name.StartsWith(SessionReadPrefix, StringComparison.Ordinal)));

    // The webhook cases whose outcome is a signal rather than "ignored".
    public static TheoryData<string> SignalWebhooks => new(Fixtures.Payloads(WebhookFolder)
        .Where(name => Fixtures.Json($"{WebhookFolder}/{name}.signal.json") is JsonObject));

    [Theory]
    [MemberData(nameof(Webhooks))]
    public async Task a_recorded_webhook_raises_the_signal_written_beside_it(string name)
    {
        var (outcome, http, reads) = await ReceiveAsync(name);

        outcome.Failure.Should().BeNull();
        // The SDK's own JSON for the signal, so the names it writes are checked as well as what it raised.
        JsonNode actual = outcome.Signal is null ? JsonValue.Create("ignored") : SignalJson.Of(outcome.Signal);
        SignalJson.Canonical(actual).Should().Be(
            SignalJson.Canonical(Fixtures.Json($"{WebhookFolder}/{name}.signal.json")));
        http.Lines.Should().Equal(reads.Keys);
    }

    [Theory]
    [MemberData(nameof(SignalWebhooks))]
    public async Task a_recorded_signal_reads_back_as_the_signal_the_webhook_raises(string name)
    {
        var (outcome, _, _) = await ReceiveAsync(name);

        SignalJson.Read(Fixtures.Text($"{WebhookFolder}/{name}.signal.json")).Should().BeEquivalentTo(outcome.Signal,
            options => options.ComparingRecordsByMembers().RespectingRuntimeTypes());
    }

    [Theory]
    [MemberData(nameof(Webhooks))]
    public async Task every_recorded_webhook_is_named_for_the_event_it_delivered(string name)
    {
        var (outcome, _, _) = await ReceiveAsync(name);
        var root = Fixtures.Json($"{WebhookFolder}/{name}.json")!;

        outcome.EventId.Should().Be(root["id"]!.GetValue<string>());
        outcome.EventType.Should().Be(root["type"]!.GetValue<string>());
        outcome.OccurredAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(root["created"]!.GetValue<long>()));
    }

    [Theory]
    [MemberData(nameof(SessionReads))]
    public async Task a_recorded_session_read_gives_the_lookup_written_beside_it(string name)
    {
        var reply = Fixtures.Text($"{ReadFolder}/{name}.json");
        var sessionId = JsonNode.Parse(reply)!["id"]!.GetValue<string>();
        var http = new StripeHttp().On($"GET /v1/checkout/sessions/{sessionId}?expand[]=line_items&expand[]=invoice", reply);

        var lookup = await StripeTestHost.Provider(http).GetPurchaseAsync(sessionId);

        var actual = new JsonObject
        {
            ["completed"] = lookup.IsCompleted,
            ["purchased"] = lookup.Purchase is null ? null : SignalJson.Of(lookup.Purchase),
        };
        SignalJson.Canonical(actual).Should().Be(SignalJson.Canonical(Fixtures.Json($"{ReadFolder}/{name}.lookup.json")));
    }

    [Fact]
    public void every_recorded_webhook_has_its_outcome_beside_it_and_no_outcome_is_left_over()
    {
        var payloads = Fixtures.Payloads(WebhookFolder);

        Fixtures.Files(WebhookFolder).Where(file => !file.EndsWith(ReadsSuffix, StringComparison.Ordinal)).Should().BeEquivalentTo(
            payloads.SelectMany(name => new[] { $"{name}.json", $"{name}.signal.json" }));
    }

    [Fact]
    public void every_session_read_has_its_lookup_beside_it_and_every_other_read_is_named_by_a_webhook()
    {
        var reads = Fixtures.Payloads(ReadFolder);
        var named = Fixtures.Payloads(WebhookFolder).SelectMany(name => Fixtures.Reads($"{WebhookFolder}/{name}").Values).ToHashSet();
        var lookups = Fixtures.Files(ReadFolder).Where(file => file.EndsWith(".lookup.json", StringComparison.Ordinal)).ToList();

        lookups.Should().BeEquivalentTo(reads.Where(name => name.StartsWith(SessionReadPrefix, StringComparison.Ordinal)).Select(name => $"{name}.lookup.json"));
        reads.Where(name => !name.StartsWith(SessionReadPrefix, StringComparison.Ordinal)).Should().BeSubsetOf(named);
    }

    [Fact]
    public void every_reads_file_is_beside_a_recorded_webhook_and_names_recorded_reads()
    {
        var webhooks = Fixtures.Payloads(WebhookFolder);
        var reads = Fixtures.Payloads(ReadFolder);
        var cases = Fixtures.Files(WebhookFolder)
            .Where(file => file.EndsWith(ReadsSuffix, StringComparison.Ordinal))
            .Select(file => file[..^ReadsSuffix.Length])
            .ToList();

        cases.Should().BeSubsetOf(webhooks);
        foreach (var name in cases)
        {
            var named = Fixtures.Reads($"{WebhookFolder}/{name}");
            named.Should().NotBeEmpty($"{name}{ReadsSuffix} names the reads the case needs");
            named.Keys.Should().AllSatisfy(request => request.Should().StartWith("GET /v1/"));
            named.Values.Should().BeSubsetOf(reads);
        }
    }

    [Fact]
    public void the_recorded_events_cover_every_mapped_event_and_the_others_are_ignored_as_unmapped()
    {
        var types = Fixtures.Payloads(WebhookFolder)
            .Select(name => (Name: name, Type: Fixtures.Json($"{WebhookFolder}/{name}.json")!["type"]!.GetValue<string>()))
            .ToList();

        types.Select(t => t.Type).Distinct().Should().Contain(StripeEvents.MappedEvents);
        types.Where(t => !StripeEvents.MappedEvents.Contains(t.Type))
            .Should().NotBeEmpty("an event PaySignal doesn't map is recorded too")
            .And.AllSatisfy(t => Fixtures.Json($"{WebhookFolder}/{t.Name}.signal.json")!.GetValue<string>().Should().Be("ignored"));
    }

    [Fact]
    public void the_recorded_events_are_in_the_api_version_the_provider_reads()
    {
        foreach (var name in Fixtures.Payloads(WebhookFolder))
            Fixtures.Json($"{WebhookFolder}/{name}.json")!["api_version"]!.GetValue<string>().Should().Be(StripeProvider.ApiVersion, name);
    }

    /// <summary>
    /// Delivers a recorded webhook, signed with the test secret, answering the reads its <c>.reads.json</c> names with
    /// their recorded replies. A request the case doesn't name finds no reply, and fails the delivery.
    /// </summary>
    private static async Task<(WebhookOutcome Outcome, StripeHttp Http, IReadOnlyDictionary<string, string> Reads)> ReceiveAsync(string name)
    {
        var reads = Fixtures.Reads($"{WebhookFolder}/{name}");
        var http = new StripeHttp();
        foreach (var (request, read) in reads)
            http.On(request, Fixtures.Text($"{ReadFolder}/{read}.json"));

        var outcome = await StripeTestHost.OutcomeFor(Fixtures.Text($"{WebhookFolder}/{name}.json"), http);
        return (outcome, http, reads);
    }
}
