using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Tests.Stripe.TestSupport;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.Stripe;

/// <summary>
/// A completed Checkout Session raises <see cref="Purchased"/> only when its metadata carries the signature
/// <c>CreateCheckoutAsync</c> stamps, for a price it bought. The recorded sessions were signed with a recording key
/// over the real subject, so these sign the session read again with the test key, as a checkout of this app's would be.
/// </summary>
public class StripePurchaseTests
{
    private const string Webhooks = "stripe/webhook";
    private const string Reads = "stripe/api";

    private static string ReadPath(string sessionId) => $"GET /v1/checkout/sessions/{sessionId}?expand[]=line_items&expand[]=invoice";

    /// <summary>A recorded purchase webhook, with the session read it needs answered by its recorded reply, signed or as given.</summary>
    private static async Task<(WebhookOutcome Outcome, StripeHttp Http)> DeliverAsync(
        string webhook, string read, Func<string, string>? signRead = null, Func<string, string>? editWebhook = null,
        Action<global::PaySignal.Stripe.StripeOptions>? configure = null)
    {
        var body = Fixtures.Text($"{Webhooks}/{webhook}.json");
        var reply = Fixtures.Text($"{Reads}/{read}.json");
        var sessionId = JsonNode.Parse(reply)!["id"]!.GetValue<string>();
        var http = new StripeHttp().On(ReadPath(sessionId), (signRead ?? (r => StripeTestHost.WithCheckoutSignature(r)))(reply));

        var outcome = await StripeTestHost.OutcomeFor(editWebhook is null ? body : editWebhook(body), http, configure);
        return (outcome, http);
    }

    [Fact]
    public async Task a_signed_one_off_raises_purchased_with_its_subject_item_app_data_and_price()
    {
        var (outcome, http) = await DeliverAsync("checkout-session-completed-one-off", "get-checkout-session-one-off");

        var purchased = outcome.Signal.Should().BeOfType<Purchased>().Subject;
        purchased.Provider.Should().Be("stripe");
        purchased.Subject.Should().StartWith("scrub-subject-");
        purchased.Item.Should().Be("professional");
        purchased.AppData.Should().ContainKey("account_id").And.HaveCount(1);
        purchased.PriceIds.Should().Equal("price_1Ufga88TvY565vhyeYWGAFAA");
        purchased.TermEndsAt.Should().BeNull("a one-time payment has no term");
        purchased.Refs.TransactionId.Should().Be("cs_test_a0k0xsM6fRgMoDYE4xlWGb78QyrNPU6XTHc6RbvZQ8eUH80Vy77eCb0RFz");
        purchased.Refs.SubscriptionId.Should().BeNull();
        purchased.Refs.CustomerId.Should().StartWith("cus_scrub");
        purchased.EventId.Should().Be("evt_1Ufgch8TvY565vhyowdy451i");
        http.Lines.Should().ContainSingle();
    }

    [Fact]
    public async Task a_signed_subscription_raises_purchased_with_the_end_of_the_term_its_first_invoice_paid_for()
    {
        var (outcome, _) = await DeliverAsync("checkout-session-completed-subscription", "get-checkout-session-subscription");

        var purchased = outcome.Signal.Should().BeOfType<Purchased>().Subject;
        purchased.Refs.SubscriptionId.Should().Be("sub_1UfgdM8TvY565vhyQa2NJEU1");
        purchased.PriceIds.Should().Equal("price_1Ufga98TvY565vhyrgQD7WkG");
        // The first invoice's month, though the subscription has renewed since it was recorded.
        purchased.TermEndsAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1798206792));
    }

    [Theory]
    [InlineData("checkout-session-completed-trial", "get-checkout-session-trial")]
    [InlineData("checkout-session-completed-trial-no-card", "get-checkout-session-trial-no-card")]
    [InlineData("checkout-session-completed-free-one-off", "get-checkout-session-free-one-off")]
    [InlineData("checkout-session-completed-free-subscription", "get-checkout-session-free-subscription")]
    public async Task a_trial_or_a_full_coupon_completes_as_paid_with_nothing_charged_and_raises_purchased(string webhook, string read)
    {
        var (outcome, _) = await DeliverAsync(webhook, read);

        outcome.Signal.Should().BeOfType<Purchased>();
    }

    [Fact]
    public async Task a_purchase_names_the_coupon_the_session_had_as_its_discount()
    {
        var (outcome, _) = await DeliverAsync("checkout-session-completed-free-subscription", "get-checkout-session-free-subscription");

        outcome.Signal.Should().BeOfType<Purchased>().Which.DiscountId.Should().Be("OlYk7HgQ");
    }

    [Fact]
    public async Task a_purchase_without_a_coupon_names_no_discount()
    {
        var (outcome, _) = await DeliverAsync("checkout-session-completed-one-off", "get-checkout-session-one-off");

        outcome.Signal.Should().BeOfType<Purchased>().Which.DiscountId.Should().BeNull();
    }

    [Fact]
    public async Task a_trial_ends_its_term_when_the_trial_does()
    {
        var (outcome, _) = await DeliverAsync("checkout-session-completed-trial", "get-checkout-session-trial");

        // The trial's end, as the subscription recorded it (trial_end 1796219599).
        outcome.Signal.Should().BeOfType<Purchased>().Which.TermEndsAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1796219599));
    }

    [Fact]
    public async Task a_session_stripe_reports_as_no_payment_required_raises_purchased_as_a_paid_one_does()
    {
        var (outcome, _) = await DeliverAsync(
            "checkout-session-completed-trial-no-card",
            "get-checkout-session-trial-no-card",
            editWebhook: body => StripeTestHost.Edited(body, root => StripeTestHost.ObjectOf(root)["payment_status"] = "no_payment_required"));

        outcome.Signal.Should().BeOfType<Purchased>();
    }

    [Fact]
    public async Task a_payment_that_settles_later_raises_nothing_when_it_completes_and_purchased_once_it_is_paid()
    {
        var unpaid = await StripeTestHost.OutcomeFor(Fixtures.Text($"{Webhooks}/checkout-session-completed-unpaid.json"));
        var (paid, _) = await DeliverAsync("checkout-session-async-payment-succeeded", "get-checkout-session-bank-debit");

        unpaid.Signal.Should().BeNull();
        unpaid.Detail.Should().Contain("completed unpaid").And.Contain("checkout.session.async_payment_succeeded");
        paid.Signal.Should().BeOfType<Purchased>().Which.Refs.TransactionId.Should().Be("cs_test_a0AdOgmbe5skfP92Dlw125UkNYvQnHXq043nav4MmxWOzTatAN9dOK9LVY");
    }

    [Fact]
    public async Task metadata_changed_after_checkout_raises_nothing_and_the_log_says_why()
    {
        var (outcome, _) = await DeliverAsync(
            "checkout-session-completed-one-off",
            "get-checkout-session-one-off",
            signRead: reply => StripeTestHost.Edited(StripeTestHost.WithCheckoutSignature(reply), session => session["metadata"]!["item"] = "enterprise"));

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("does not verify").And.NotContain("enterprise", "the log never repeats the metadata");
    }

    [Fact]
    public async Task a_signature_made_for_another_price_raises_nothing()
    {
        var (outcome, _) = await DeliverAsync(
            "checkout-session-completed-one-off",
            "get-checkout-session-one-off",
            signRead: reply => StripeTestHost.WithCheckoutSignature(reply, priceId: "price_cheaper"));

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("does not verify");
    }

    [Fact]
    public async Task a_session_with_no_signature_raises_nothing_and_is_never_read()
    {
        var body = StripeTestHost.Edited(
            Fixtures.Text($"{Webhooks}/checkout-session-completed-one-off.json"),
            root => StripeTestHost.ObjectOf(root)["metadata"]!.AsObject().Remove("signature"));
        var http = new StripeHttp();

        var outcome = await StripeTestHost.OutcomeFor(body, http);

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("carries no signature").And.Contain("Payment Link");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task a_session_from_outside_paysignal_raises_nothing_and_is_never_read()
    {
        var body = StripeTestHost.Edited(
            Fixtures.Text($"{Webhooks}/checkout-session-completed-one-off.json"),
            root => StripeTestHost.ObjectOf(root)["metadata"] = new JsonObject());
        var http = new StripeHttp();

        var outcome = await StripeTestHost.OutcomeFor(body, http);

        outcome.Detail.Should().Contain("does not carry both subject and item");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task without_a_signing_key_nothing_is_raised_and_nothing_is_read()
    {
        var http = new StripeHttp();

        var outcome = await StripeTestHost.OutcomeFor(
            Fixtures.Text($"{Webhooks}/checkout-session-completed-one-off.json"), http, options => options.CheckoutSigningKey = null);

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("CheckoutSigningKey is not set");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task a_setup_session_buys_nothing_whatever_its_status()
    {
        var body = StripeTestHost.Edited(Fixtures.Text($"{Webhooks}/checkout-session-completed-trial-no-card.json"), root =>
        {
            StripeTestHost.ObjectOf(root)["mode"] = "setup";
            StripeTestHost.ObjectOf(root)["payment_status"] = "no_payment_required";
        });

        var outcome = await StripeTestHost.OutcomeFor(body);

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("its mode is setup");
    }

    [Fact]
    public async Task a_session_stripe_no_longer_has_is_acknowledged_rather_than_failed()
    {
        var body = Fixtures.Text($"{Webhooks}/checkout-session-completed-one-off.json");
        var http = new StripeHttp().On(
            ReadPath("cs_test_a0k0xsM6fRgMoDYE4xlWGb78QyrNPU6XTHc6RbvZQ8eUH80Vy77eCb0RFz"),
            HttpStatusCode.NotFound,
            """{"error":{"message":"No such checkout.session"}}""");

        var outcome = await StripeTestHost.OutcomeFor(body, http);

        outcome.Failure.Should().BeNull();
        outcome.Detail.Should().Contain("Stripe has no Checkout Session");
    }

    [Fact]
    public async Task a_session_read_that_fails_fails_the_delivery_with_the_event_named()
    {
        var body = Fixtures.Text($"{Webhooks}/checkout-session-completed-one-off.json");
        var http = new StripeHttp().On(
            ReadPath("cs_test_a0k0xsM6fRgMoDYE4xlWGb78QyrNPU6XTHc6RbvZQ8eUH80Vy77eCb0RFz"),
            HttpStatusCode.InternalServerError,
            """{"error":{"message":"An unknown error occurred"}}""");

        var outcome = await StripeTestHost.OutcomeFor(body, http);

        outcome.Failure.Should().BeOfType<PaySignalException>().Which.Message.Should().Contain("500");
        outcome.EventId.Should().Be("evt_1Ufgch8TvY565vhyowdy451i");
        outcome.EventType.Should().Be("checkout.session.completed");
    }

    [Fact]
    public async Task the_lookup_returns_the_purchase_the_webhook_raises_and_says_whether_it_is_paid()
    {
        var reply = StripeTestHost.WithCheckoutSignature(Fixtures.Text($"{Reads}/get-checkout-session-subscription.json"));
        var sessionId = JsonNode.Parse(reply)!["id"]!.GetValue<string>();

        var lookup = await StripeTestHost.Provider(new StripeHttp().On(ReadPath(sessionId), reply)).GetPurchaseAsync(sessionId);
        var (delivered, _) = await DeliverAsync("checkout-session-completed-subscription", "get-checkout-session-subscription");

        lookup.IsCompleted.Should().BeTrue();
        lookup.Purchase.Should().BeEquivalentTo(
            delivered.Signal.Should().BeOfType<Purchased>().Subject with { EventId = null, OccurredAt = null });
    }

    [Fact]
    public async Task an_open_session_is_not_completed_but_still_names_its_purchase_once_signed()
    {
        var reply = Fixtures.Text($"{Reads}/get-checkout-session-open.json");
        var sessionId = JsonNode.Parse(reply)!["id"]!.GetValue<string>();
        var signed = StripeTestHost.WithCheckoutSignature(reply);

        var lookup = await StripeTestHost.Provider(new StripeHttp().On(ReadPath(sessionId), signed)).GetPurchaseAsync(sessionId);

        lookup.IsCompleted.Should().BeFalse();
        lookup.Purchase.Should().NotBeNull("the app checks a purchase belongs to the caller before saying anything about it");
    }
}
