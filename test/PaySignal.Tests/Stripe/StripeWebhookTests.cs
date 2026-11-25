using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Tests.Stripe.TestSupport;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.Stripe;

/// <summary>
/// What the recorded events don't show on their own: states the sandbox run didn't reach, made by changing one field of
/// a recorded payload, and what the provider does when a read it needs comes back empty or fails.
/// </summary>
public class StripeWebhookTests
{
    private const string Webhooks = "stripe/webhook";

    private static string Recorded(string name) => Fixtures.Text($"{Webhooks}/{name}.json");

    private static string With(string name, Action<JsonObject> edit) =>
        StripeTestHost.Edited(Recorded(name), root => edit(StripeTestHost.ObjectOf(root)));

    [Theory]
    [InlineData("cancel_at", 1800000000L, null)]
    [InlineData("pause_collection", null, "keep_as_draft")]
    public async Task a_subscription_with_an_end_date_or_paused_collection_does_not_renew(string field, long? at, string? behavior)
    {
        var body = With("customer-subscription-updated-metadata", subscription =>
            subscription[field] = at is { } seconds ? JsonValue.Create(seconds) : new JsonObject { ["behavior"] = behavior });

        var outcome = await StripeTestHost.OutcomeFor(body);

        outcome.Signal.Should().BeOfType<RenewalChanged>().Which.WillRenew.Should().BeFalse();
    }

    [Theory]
    [InlineData("trialing", true)]
    [InlineData("past_due", false)]
    [InlineData("unpaid", false)]
    [InlineData("paused", false)]
    [InlineData("canceled", false)]
    public async Task only_an_active_or_trialing_subscription_renews(string status, bool willRenew)
    {
        var body = With("customer-subscription-updated-metadata", subscription => subscription["status"] = status);

        var outcome = await StripeTestHost.OutcomeFor(body);

        outcome.Signal.Should().BeOfType<RenewalChanged>().Which.WillRenew.Should().Be(willRenew);
    }

    [Fact]
    public async Task a_subscriptions_first_invoice_is_not_a_renewal_and_the_log_says_why()
    {
        var outcome = await StripeTestHost.OutcomeFor(Recorded("invoice-paid-subscription-create"));

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("billing_reason is subscription_create").And.Contain("Purchased");
    }

    [Fact]
    public async Task a_renewal_ends_at_its_subscription_lines_period_end()
    {
        var outcome = await StripeTestHost.OutcomeFor(Recorded("invoice-paid-subscription-cycle"));

        var renewed = outcome.Signal.Should().BeOfType<Renewed>().Subject;
        renewed.Refs.TransactionId.Should().Be("in_1Ufgfl8TvY565vhy5QsrqQvq");
        renewed.Refs.SubscriptionId.Should().Be("sub_1UfgdM8TvY565vhyQa2NJEU1");
        renewed.PeriodEndsAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1800885192));
    }

    [Fact]
    public async Task a_renewal_that_names_no_subscription_raises_nothing()
    {
        var body = With("invoice-paid-subscription-cycle", invoice => invoice["parent"] = null);

        var outcome = await StripeTestHost.OutcomeFor(body);

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("names no subscription or no period end");
    }

    [Fact]
    public async Task a_refund_of_part_of_a_payment_raises_nothing_and_reads_nothing()
    {
        var http = new StripeHttp();

        var outcome = await StripeTestHost.OutcomeFor(Recorded("charge-refunded-one-off-part"), http);

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("refunded in part");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task a_refunded_payment_no_checkout_or_invoice_made_raises_nothing()
    {
        const string pi = "pi_3Ufgcf8TvY565vhy1qJRKSA5";
        var http = new StripeHttp()
            .On("GET /v1/refunds?charge=ch_3Ufgcf8TvY565vhy12JBhNOF&limit=1", Fixtures.Text("stripe/api/list-refunds-one-off.json"))
            .On($"GET /v1/checkout/sessions?payment_intent={pi}", Fixtures.Text("stripe/api/list-checkout-sessions-empty.json"))
            .On($"GET /v1/invoice_payments?payment[type]=payment_intent&payment[payment_intent]={pi}&expand[]=data.invoice", """{"object":"list","data":[],"has_more":false}""");

        var outcome = await StripeTestHost.OutcomeFor(Recorded("charge-refunded-one-off"), http);

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain($"payment {pi} came from no Checkout Session and no invoice");
    }

    [Fact]
    public async Task a_dispute_whose_read_fails_fails_the_delivery_with_the_event_named()
    {
        var http = new StripeHttp().Fail(
            "GET /v1/checkout/sessions?payment_intent=pi_3UfgdT8TvY565vhy1T4aDCBq",
            new HttpRequestException("connection refused"));

        var outcome = await StripeTestHost.OutcomeFor(Recorded("charge-dispute-funds-withdrawn-one-off"), http);

        outcome.Failure.Should().BeOfType<HttpRequestException>();
        outcome.EventId.Should().Be("evt_1UfgdV8TvY565vhy20tkScTJ");
    }

    [Fact]
    public async Task a_subscriptions_first_payment_names_its_checkout_and_a_later_one_its_invoice()
    {
        var withdrawn = (await FixtureSignal("charge-dispute-funds-withdrawn-subscription"))!;
        var renewal = (await FixtureSignal("charge-refunded-renewal"))!;

        withdrawn.Refs.TransactionId.Should().StartWith("cs_test_");
        withdrawn.Refs.SubscriptionId.Should().Be("sub_1UfgdZ8TvY565vhyqraJLmFK");
        withdrawn.Refs.AdjustmentId.Should().Be("du_1UfgdY8TvY565vhyIbtLcuS6");
        renewal.Refs.TransactionId.Should().Be("in_1Ufgfl8TvY565vhy5QsrqQvq");
        renewal.Refs.AdjustmentId.Should().StartWith("re_");
    }

    [Fact]
    public async Task an_event_paysignal_does_not_map_is_acknowledged_and_says_so()
    {
        var outcome = await StripeTestHost.OutcomeFor(Recorded("customer-subscription-created"));

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Be("customer.subscription.created evt_1UfgdO8TvY565vhyzxLmFj35: it is not an event PaySignal maps.");
    }

    [Fact]
    public async Task a_signed_body_that_is_not_json_is_acknowledged()
    {
        var outcome = await StripeTestHost.OutcomeFor("not json");

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Contain("not JSON");
    }

    [Fact]
    public async Task an_event_with_no_data_object_is_acknowledged_and_says_so()
    {
        var outcome = await StripeTestHost.OutcomeFor("""{"id":"evt_1","type":"invoice.paid","created":1800000000}""");

        outcome.Signal.Should().BeNull();
        outcome.Detail.Should().Be("invoice.paid evt_1: it has no data object.");
    }

    // The signal a recorded webhook raises, with the reads its .reads.json names answered.
    private static async Task<PaymentSignal?> FixtureSignal(string name)
    {
        var http = new StripeHttp();
        foreach (var (request, read) in Fixtures.Reads($"{Webhooks}/{name}"))
            http.On(request, HttpStatusCode.OK, Fixtures.Text($"stripe/api/{read}.json"));

        return (await StripeTestHost.OutcomeFor(Recorded(name), http)).Signal;
    }
}
