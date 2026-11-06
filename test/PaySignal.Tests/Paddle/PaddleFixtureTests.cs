using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Tests.Paddle.TestSupport;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.Paddle;

/// <summary>
/// Real Paddle payloads, recorded in the sandbox and scrubbed: each gives the outcome written beside it. They
/// record what the reader does today, so a change to what an event raises changes the file beside it too. A webhook
/// that needs an API read gets the recorded reply its <c>.reads.json</c> names, and makes no other call. The cases
/// and how each was made are in <c>test/fixtures/paddle/README.md</c>.
/// </summary>
public class PaddleFixtureTests
{
    private const string WebhookFolder = "paddle/webhook";
    private const string ReadFolder = "paddle/api";
    private const string ReadsSuffix = ".reads.json";

    public static TheoryData<string> Webhooks => new(Fixtures.Payloads(WebhookFolder));

    public static TheoryData<string> TransactionReads => new(Fixtures.Payloads(ReadFolder));

    // The webhook cases whose outcome is a signal rather than "ignored".
    public static TheoryData<string> SignalWebhooks => new(Fixtures.Payloads(WebhookFolder)
        .Where(name => Fixtures.Json($"{WebhookFolder}/{name}.signal.json") is JsonObject));

    [Theory]
    [MemberData(nameof(Webhooks))]
    public async Task a_recorded_webhook_raises_the_signal_written_beside_it(string name)
    {
        var (outcome, http, reads) = await ReceiveAsync(name);

        outcome.IsRejected.Should().BeFalse("the webhook was signed with the configured secret");
        // The SDK's own JSON for the signal, so the names it writes are checked as well as what it raised.
        JsonNode actual = outcome.Signal is null ? JsonValue.Create("ignored") : SignalJson.Of(outcome.Signal);
        SignalJson.Canonical(actual).Should().Be(
            SignalJson.Canonical(Fixtures.Json($"{WebhookFolder}/{name}.signal.json")));
        http.Requests.Select(sent => $"{sent.Method} {sent.Path}").Should().Equal(reads.Keys);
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

        Fixtures.Files(folder).Where(file => !file.EndsWith(ReadsSuffix, StringComparison.Ordinal)).Should().BeEquivalentTo(
            payloads.SelectMany(name => new[] { $"{name}.json", $"{name}{outcome}" }));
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
            named.Keys.Should().AllSatisfy(request => request.Should().StartWith("GET /"));
            named.Values.Should().BeSubsetOf(reads);
        }
    }

    /// <summary>
    /// Delivers a recorded webhook, signed with the test secret, answering the reads its <c>.reads.json</c> names
    /// with their recorded replies. A request the case doesn't name finds no reply, and throws.
    /// </summary>
    private static async Task<(WebhookOutcome Outcome, RoutedPaddleHttp Http, IReadOnlyDictionary<string, string> Reads)>
        ReceiveAsync(string name)
    {
        var reads = Fixtures.Reads($"{WebhookFolder}/{name}");
        var http = new RoutedPaddleHttp();
        foreach (var (request, read) in reads)
            http.On(PathOf(request), HttpStatusCode.OK, Fixtures.Text($"{ReadFolder}/{read}.json"));

        var outcome = await PaddleTestHost.Provider(http)
            .ReadWebhookAsync(PaddleTestHost.Signed(Fixtures.Text($"{WebhookFolder}/{name}.json")), PaddleTestHost.Now);
        return (outcome, http, reads);
    }

    // "GET /transactions/txn_1?include=adjustments" -> "/transactions/txn_1", the path RoutedPaddleHttp routes by.
    private static string PathOf(string request)
    {
        var target = request[(request.IndexOf(' ', StringComparison.Ordinal) + 1)..];
        var query = target.IndexOf('?', StringComparison.Ordinal);
        return query < 0 ? target : target[..query];
    }
}
