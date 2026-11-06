using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Paddle;
using PaySignal.Tests.Paddle.TestSupport;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.Paddle;

/// <summary>
/// What a completed transaction must pass to raise <see cref="Purchased"/>, on the payloads recorded in the sandbox
/// (<c>test/fixtures/paddle/README.md</c>). A checkout opened in the browser carries whatever custom data the buyer
/// gave it, and the transactions Paddle makes for an existing subscription carry that subscription's, so neither may
/// raise one. The app's own checkout still does.
/// </summary>
public class PaddlePurchaseCheckTests
{
    // The price both recorded checkouts paid: Professional. The subscription later moved to Enterprise.
    private const string ProfessionalPrice = "pri_01kr3mr18fd1mep6brwv2eq1mb";
    private const string EnterprisePrice = "pri_01kr57me40frzayt8y3dt295t9";

    private static string Recorded(string name) => Fixtures.Text($"paddle/webhook/{name}.json");

    // The recorded payload with one change to its transaction, as a buyer's own checkout, or another kind of
    // transaction, would have it.
    private static string Edited(string body, Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(body)!.AsObject();
        edit(root["data"]!.AsObject());
        return root.ToJsonString();
    }

    private static string WithCustomData(string body, string key, string value) =>
        Edited(body, transaction => transaction["custom_data"]![key] = value);

    private static string WithOrigin(string body, string origin) =>
        Edited(body, transaction => transaction["origin"] = origin);

    private static async Task<string> WhyIgnored(string body, Action<PaddleOptions>? configure = null)
    {
        var outcome = await PaddleTestHost.OutcomeFor(body, configure);

        outcome.Signal.Should().BeNull();
        return outcome.Detail!;
    }

    private const string Unsigned =
        "its custom_data carries no signature, so it did not come from a checkout this app signed: "
        + "it was opened in the browser, or made before checkouts were signed.";

    private const string DoesNotVerify =
        "its signature does not verify with this app's CheckoutSigningKey against its custom_data and the prices it bought: "
        + "the custom_data was changed after checkout, it paid for another price, or it was signed with another key.";

    // ── A checkout opened in the browser ──────────────────────────────────────

    [Fact]
    public async Task a_checkout_opened_from_paddle_js_with_hand_made_custom_data_raises_nothing_and_the_log_says_why()
    {
        // Recorded on pre: the Professional price paid with plan "enterprise" set in the browser.
        var detail = await WhyIgnored(Recorded("transaction-completed-web"));

        detail.Should().Be($"transaction.completed evt_01m6px66akqw75wpc7q6qc003b: {Unsigned}");
        detail.Should().NotContain("enterprise").And.NotContain("scrub-subject", "the reason never repeats the buyer's data");
    }

    [Fact]
    public async Task a_browser_checkout_reusing_the_signature_of_the_buyers_own_checkout_with_another_plan_raises_nothing()
    {
        // The buyer's own checkout of this price was signed for "professional"; they changed the plan and kept the signature.
        var body = WithCustomData(
            PaddleTestHost.WithCheckoutSignature(WithCustomData(Recorded("transaction-completed-web"), "plan", "professional")),
            "plan",
            "enterprise");

        (await WhyIgnored(body)).Should().EndWith(DoesNotVerify);
    }

    [Fact]
    public async Task a_browser_checkout_reusing_a_signature_made_for_another_price_raises_nothing()
    {
        // Signed by the app for "enterprise" on the Enterprise price, paid with the Professional price.
        var body = PaddleTestHost.WithCheckoutSignature(Recorded("transaction-completed-web"), EnterprisePrice);

        (await WhyIgnored(body)).Should().EndWith(DoesNotVerify);
    }

    [Theory]
    [InlineData("license_id", "lic-of-another-account")]
    [InlineData("account_id", "00000000-0000-4000-8000-another000000")]
    [InlineData("product_id", "authstack")]
    public async Task a_browser_checkout_that_adds_or_changes_app_data_after_signing_raises_nothing(string key, string value)
    {
        var signed = PaddleTestHost.WithCheckoutSignature(WithCustomData(Recorded("transaction-completed-web"), "plan", "professional"));

        (await WhyIgnored(WithCustomData(signed, key, value))).Should().EndWith(DoesNotVerify);
    }

    [Fact]
    public async Task a_checkout_signed_with_another_apps_key_raises_nothing()
    {
        var body = PaddleTestHost.WithCheckoutSignature(Recorded("transaction-completed-api"), key: "another_apps_key");

        (await WhyIgnored(body)).Should().EndWith(DoesNotVerify);
    }

    // ── Transactions Paddle makes for an existing subscription ────────────────

    // Each carries the subscription's custom_data. Once checkouts are signed that includes the checkout's
    // signature, for a price the transaction also bought, so the signature alone would let it through.
    public static TheoryData<string, string> SubscriptionTransactions => new()
    {
        // A card change in the customer portal: a transaction of zero.
        { "subscription_payment_method_change", Recorded("transaction-completed-subscription-payment-method-change") },
        // A change of price, prorated and charged at once.
        { "subscription_update", Recorded("transaction-completed-subscription-update") },
        // A one-off charge on the subscription. The sandbox run made none, so it is the proration with its
        // origin changed: the payload is the same shape, and only the origin decides.
        { "subscription_charge", WithOrigin(Recorded("transaction-completed-subscription-update"), "subscription_charge") },
    };

    [Theory]
    [MemberData(nameof(SubscriptionTransactions))]
    public async Task a_transaction_paddle_makes_for_an_existing_subscription_raises_nothing_and_the_log_names_its_origin(
        string origin, string recorded)
    {
        var detail = await WhyIgnored(recorded);

        detail.Should().EndWith($": its origin is {origin}, not a checkout (web or api), so it is not a new purchase.");
    }

    [Theory]
    [MemberData(nameof(SubscriptionTransactions))]
    public async Task a_transaction_paddle_makes_for_an_existing_subscription_raises_nothing_even_with_the_checkouts_signature(
        string origin, string recorded)
    {
        var signed = PaddleTestHost.WithCheckoutSignature(recorded, ProfessionalPrice);

        (await WhyIgnored(signed)).Should().Contain($"its origin is {origin}");
        (await PaddleTestHost.SignalFor(WithOrigin(signed, "api"))).Should().BeOfType<Purchased>(
            "its custom_data is a signed checkout's, so only its origin keeps it from raising a second Purchased");
    }

    // ── The app's own checkout ────────────────────────────────────────────────

    [Fact]
    public async Task a_checkout_made_by_create_checkout_raises_purchased_with_the_prices_it_bought()
    {
        // The recorded checkout, with the custom_data CreateCheckoutAsync now sends for the same buyer, plan and price.
        var recorded = JsonNode.Parse(Recorded("transaction-completed-api"))!.AsObject();
        var stamped = recorded["data"]!["custom_data"]!.AsObject();
        var appData = stamped
            .Where(pair => pair.Key is not ("subject" or "plan"))
            .ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>());

        var http = new FakePaddleHttp(HttpStatusCode.OK, """{"data":{"id":"txn_01m6pwkxz4hv5a873wdsdb5j3n"}}""");
        await PaddleTestHost.Provider(http).CreateCheckoutAsync(new CheckoutRequest(
            ProfessionalPrice, stamped["subject"]!.GetValue<string>(), stamped["plan"]!.GetValue<string>(), appData));
        recorded["data"]!["custom_data"] = JsonNode.Parse(http.Only.Body!)!["custom_data"]!.DeepClone();

        var purchased = (await PaddleTestHost.SignalFor(recorded.ToJsonString())).Should().BeOfType<Purchased>().Subject;

        purchased.Plan.Should().Be("professional");
        purchased.Subject.Should().Be("scrub-subject-fb34546a03fa");
        purchased.AppData.Should().BeEquivalentTo(appData, "the signature is PaySignal's, not app data");
        purchased.PriceIds.Should().Equal(ProfessionalPrice);
        purchased.Refs.TransactionId.Should().Be("txn_01m6pwkxz4hv5a873wdsdb5j3n");
    }

    [Fact]
    public async Task a_checkout_made_before_checkouts_were_signed_raises_nothing_and_the_log_says_why()
    {
        // Recorded on pre with the SDK before this check: the app's own checkout, with no signature.
        (await WhyIgnored(Recorded("transaction-completed-api"))).Should()
            .Be($"transaction.completed evt_01m6pwn5ed0krc2me4rxetzcg0: {Unsigned}");
    }

    [Fact]
    public async Task without_a_signing_key_no_purchase_is_raised_and_the_log_names_the_setting()
    {
        var body = PaddleTestHost.WithCheckoutSignature(Recorded("transaction-completed-api"));

        (await WhyIgnored(body, options => options.CheckoutSigningKey = null))
            .Should().EndWith(": CheckoutSigningKey is not set, so the purchase cannot be verified.");
    }

    // ── Read by id, on the return page ────────────────────────────────────────

    private static async Task<PurchaseLookup> ReadById(string webhookBody)
    {
        var reply = new JsonObject { ["data"] = JsonNode.Parse(webhookBody)!["data"]!.DeepClone() }.ToJsonString();
        return await PaddleTestHost.Provider(new FakePaddleHttp(HttpStatusCode.OK, reply)).GetPurchaseAsync("txn_1");
    }

    [Fact]
    public async Task a_transaction_read_by_id_takes_the_same_check_as_the_webhook()
    {
        (await ReadById(Recorded("transaction-completed-web"))).Purchase.Should().BeNull();
        (await ReadById(Recorded("transaction-completed-subscription-payment-method-change"))).Purchase.Should().BeNull();

        var signed = await ReadById(PaddleTestHost.WithCheckoutSignature(Recorded("transaction-completed-api")));
        signed.Purchase.Should().NotBeNull().And.Subject.As<Purchased>().PriceIds.Should().Equal(ProfessionalPrice);
    }
}
