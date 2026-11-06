using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Tests.Paddle.TestSupport;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.Paddle;

/// <summary>
/// Real Paddle payloads, recorded in the sandbox and scrubbed: each gives the outcome written beside it. They
/// record what the reader does today, so a change to what an event raises changes the file beside it too. The
/// cases and how each was made are in <c>test/fixtures/paddle/README.md</c>.
/// </summary>
public class PaddleFixtureTests
{
    private const string WebhookFolder = "paddle/webhook";
    private const string ReadFolder = "paddle/api";

    public static TheoryData<string> Webhooks => new(Fixtures.Payloads(WebhookFolder));

    public static TheoryData<string> TransactionReads => new(Fixtures.Payloads(ReadFolder));

    [Theory]
    [MemberData(nameof(Webhooks))]
    public async Task a_recorded_webhook_raises_the_signal_written_beside_it(string name)
    {
        var signal = await PaddleTestHost.SignalFor(Fixtures.Text($"{WebhookFolder}/{name}.json"));

        JsonNode actual = signal is null ? JsonValue.Create("ignored") : SignalJson.Of(signal);
        SignalJson.Canonical(actual).Should().Be(
            SignalJson.Canonical(Fixtures.Json($"{WebhookFolder}/{name}.signal.json")));
    }

    [Theory]
    [MemberData(nameof(TransactionReads))]
    public async Task a_recorded_transaction_read_gives_the_lookup_written_beside_it(string name)
    {
        var reply = Fixtures.Text($"{ReadFolder}/{name}.json");
        var transactionId = JsonNode.Parse(reply)?["data"]?["id"]?.GetValue<string>()
            ?? throw new InvalidOperationException($"{name}.json names no transaction.");

        var lookup = await PaddleTestHost
            .Provider(new FakePaddleHttp(HttpStatusCode.OK, reply))
            .GetPurchaseAsync(transactionId);

        var actual = new JsonObject
        {
            ["completed"] = lookup.IsCompleted,
            ["purchased"] = lookup.Purchase is null ? null : SignalJson.Of(lookup.Purchase),
        };
        SignalJson.Canonical(actual).Should().Be(
            SignalJson.Canonical(Fixtures.Json($"{ReadFolder}/{name}.lookup.json")));
    }

    [Theory]
    [InlineData(WebhookFolder, ".signal.json")]
    [InlineData(ReadFolder, ".lookup.json")]
    public void every_recorded_payload_has_its_outcome_beside_it_and_no_outcome_is_left_over(string folder, string outcome)
    {
        var payloads = Fixtures.Payloads(folder);

        Fixtures.Files(folder).Should().BeEquivalentTo(
            payloads.SelectMany(name => new[] { $"{name}.json", $"{name}{outcome}" }));
    }
}
