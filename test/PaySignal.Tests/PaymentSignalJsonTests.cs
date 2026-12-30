using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

/// <summary>
/// Each signal's JSON is the spec's <c>Signal</c> (<c>spec/openapi.yaml</c> in the main repo): written out here in
/// the spec's names, with every field set, so an app that queues signals as JSON gets what the spec describes and
/// reads back the signal it wrote. The recorded fixtures check the same JSON for the signals Paddle raised.
/// </summary>
public class PaymentSignalJsonTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 5, 22, 59, 6, 531, TimeSpan.Zero);

    private const string RefsJson =
        """{"transactionId":"txn_1","subscriptionId":"sub_1","customerId":"ctm_1","adjustmentId":"adj_1"}""";

    private const string EventJson = "\"eventId\":\"evt_1\",\"occurredAt\":\"2026-11-05T22:59:06.531Z\"";

    private static readonly PaymentRefs Refs = new("txn_1", "sub_1", "ctm_1", "adj_1");

    private static readonly Dictionary<string, (PaymentSignal Signal, string Json)> Cases = new()
    {
        [nameof(Purchased)] = (
            new Purchased("paddle", Refs, "user-1", "pro", new Dictionary<string, string> { ["account_id"] = "acct-1" },
                TermEndsAt: At.AddYears(1), EventId: "evt_1", OccurredAt: At)
            { PriceIds = ["pri_1", "pri_2"], DiscountId = "dsc_1" },
            $$"""{"signal":"Purchased","provider":"paddle","refs":{{RefsJson}},"subject":"user-1","item":"pro","appData":{"account_id":"acct-1"},"termEndsAt":"2027-11-05T22:59:06.531Z","priceIds":["pri_1","pri_2"],"discountId":"dsc_1",{{EventJson}}}"""),
        [nameof(Renewed)] = (
            new Renewed("paddle", Refs, At.AddYears(1), "evt_1", At),
            $$"""{"signal":"Renewed","provider":"paddle","refs":{{RefsJson}},"periodEndsAt":"2027-11-05T22:59:06.531Z",{{EventJson}}}"""),
        [nameof(RenewalChanged)] = (
            new RenewalChanged("paddle", Refs, WillRenew: false, "evt_1", At),
            $$"""{"signal":"RenewalChanged","provider":"paddle","refs":{{RefsJson}},"willRenew":false,{{EventJson}}}"""),
        [nameof(Ended)] = (
            new Ended("paddle", Refs, "evt_1", At),
            $$"""{"signal":"Ended","provider":"paddle","refs":{{RefsJson}},{{EventJson}}}"""),
        [nameof(Refunded)] = (
            new Refunded("paddle", Refs, "evt_1", At),
            $$"""{"signal":"Refunded","provider":"paddle","refs":{{RefsJson}},{{EventJson}}}"""),
        [nameof(ChargedBack)] = (
            new ChargedBack("paddle", Refs, "evt_1", At),
            $$"""{"signal":"ChargedBack","provider":"paddle","refs":{{RefsJson}},{{EventJson}}}"""),
        [nameof(ChargebackReversed)] = (
            new ChargebackReversed("paddle", Refs, "evt_1", At),
            $$"""{"signal":"ChargebackReversed","provider":"paddle","refs":{{RefsJson}},{{EventJson}}}"""),
    };

    public static TheoryData<string> Kinds => new(Cases.Keys);

    [Theory]
    [MemberData(nameof(Kinds))]
    public void a_signal_serialises_to_the_specs_json(string kind)
    {
        var (signal, json) = Cases[kind];

        SignalJson.Canonical(SignalJson.Of(signal)).Should().Be(SignalJson.Canonical(JsonNode.Parse(json)));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void a_signal_names_its_kind_first(string kind)
    {
        var (signal, _) = Cases[kind];

        JsonSerializer.Serialize<PaymentSignal>(signal).Should().StartWith($$"""{"signal":"{{kind}}",""");
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void a_signal_reads_back_as_the_signal_it_was(string kind)
    {
        var (signal, json) = Cases[kind];

        var read = SignalJson.Read(json);

        read.Should().BeOfType(signal.GetType());
        read.Should().BeEquivalentTo(signal, options => options.ComparingRecordsByMembers().RespectingRuntimeTypes());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void the_apps_naming_policy_does_not_rename_a_signals_fields(string kind)
    {
        var (signal, json) = Cases[kind];
        var snakeCase = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

        var written = JsonSerializer.SerializeToNode<PaymentSignal>(signal, snakeCase);

        SignalJson.Canonical(written).Should().Be(SignalJson.Canonical(JsonNode.Parse(json)));
    }

    [Fact]
    public void the_apps_dictionary_key_policy_leaves_app_data_keys_as_the_app_sent_them()
    {
        var appData = new Dictionary<string, string> { ["accountId"] = "acct-1", ["license_id"] = "lic-1" };
        var signal = new Purchased("paddle", Refs, "user-1", "pro", appData);
        var renaming = new JsonSerializerOptions { DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower };

        var json = JsonSerializer.Serialize<PaymentSignal>(signal, renaming);
        var read = (Purchased)JsonSerializer.Deserialize<PaymentSignal>(json, renaming)!;

        JsonNode.Parse(json)!["appData"]!.AsObject().Select(pair => pair.Key).Should().Equal("accountId", "license_id");
        read.AppData.Should().Equal(appData);
    }

    [Fact]
    public void an_apps_source_generated_serialiser_can_create_the_app_data_converter()
    {
        // The generator in an app's own assembly reaches only a public type with a public parameterless constructor.
        // This project sees internals, so a source-generated context here would pass either way.
        var converter = typeof(VerbatimKeysJsonConverter);

        converter.IsPublic.Should().BeTrue("an app's JsonSerializerContext would otherwise skip it and rename appData's keys");
        converter.GetConstructor(Type.EmptyTypes).Should().NotBeNull().And.Subject.IsPublic.Should().BeTrue();
    }

    [Fact]
    public void a_signal_written_with_its_kind_later_reads_back_only_when_the_reader_allows_it()
    {
        const string json = """{"provider":"paddle","signal":"Ended","refs":{}}""";

        var strict = () => JsonSerializer.Deserialize<PaymentSignal>(json);
        var allowing = JsonSerializer.Deserialize<PaymentSignal>(
            json, new JsonSerializerOptions { AllowOutOfOrderMetadataProperties = true });

        strict.Should().Throw<NotSupportedException>();
        allowing.Should().BeOfType<Ended>();
    }

    [Fact]
    public void every_signal_the_sdk_raises_is_covered_here()
    {
        var signals = typeof(PaymentSignal).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(PaymentSignal)) && !type.IsAbstract)
            .Select(type => type.Name);

        signals.Should().BeEquivalentTo(Cases.Keys, "a new signal needs its JSON in the spec, a JsonDerivedType and a case here");
    }
}
