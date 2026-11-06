using FluentAssertions;
using PaySignal.Paddle;
using PaySignal.Tests.Paddle.TestSupport;

namespace PaySignal.Tests.Paddle;

/// <summary>
/// What each Paddle event becomes. The payloads are shaped on what Paddle sends, and hand-written, to
/// reach the edge cases one field at a time; <see cref="PaddleFixtureTests"/> checks real, recorded ones.
/// </summary>
public class PaddleWebhookTests
{
    // ── Purchases ─────────────────────────────────────────────────────────────

    // A purchase as Paddle delivers a checkout made by CreateCheckoutAsync, before its custom_data is signed.
    private const string FirstPurchaseUnsigned = """
        {
          "event_id": "evt_1",
          "event_type": "transaction.completed",
          "occurred_at": "2026-09-25T10:00:00.123456Z",
          "data": {
            "id": "txn_first_1",
            "status": "completed",
            "customer_id": "ctm_1",
            "subscription_id": "sub_1",
            "origin": "web",
            "billing_period": { "starts_at": "2026-09-25T00:00:00Z", "ends_at": "2027-09-25T00:00:00Z" },
            "items": [ { "price": { "id": "pri_pro" }, "quantity": 1 } ],
            "custom_data": {
              "subject": "user-1",
              "plan": "professional",
              "account_id": "acct-1",
              "product_id": "lpdf",
              "context_name": "My System",
              "license_id": null
            }
          }
        }
        """;

    private static readonly string FirstPurchase = PaddleTestHost.WithCheckoutSignature(FirstPurchaseUnsigned);

    [Fact]
    public async Task a_first_purchase_raises_purchased_saying_who_it_was_for_and_what_it_was()
    {
        var signal = await PaddleTestHost.SignalFor(FirstPurchase);

        var purchased = signal.Should().BeOfType<Purchased>().Subject;
        purchased.Provider.Should().Be("paddle");
        purchased.Subject.Should().Be("user-1");
        purchased.Plan.Should().Be("professional");
        purchased.Refs.Should().Be(new PaymentRefs("txn_first_1", "sub_1", "ctm_1"));
        purchased.TermEndsAt.Should().Be(DateTimeOffset.Parse("2027-09-25T00:00:00Z"));
        purchased.EventId.Should().Be("evt_1");
        purchased.OccurredAt.Should().Be(DateTimeOffset.Parse("2026-09-25T10:00:00.123456Z"));
        purchased.PriceIds.Should().Equal("pri_pro");
    }

    [Fact]
    public async Task the_apps_own_data_comes_back_untouched_and_without_the_keys_paysignal_stamps()
    {
        var purchased = (await PaddleTestHost.SignalFor(FirstPurchase)).Should().BeOfType<Purchased>().Subject;

        // license_id is null in the payload: a value that is not text is not app data.
        purchased.AppData.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["account_id"] = "acct-1",
            ["product_id"] = "lpdf",
            ["context_name"] = "My System",
        });
    }

    [Fact]
    public async Task a_renewal_checkout_carries_the_license_it_renews_in_app_data()
    {
        var body = PaddleTestHost.WithCheckoutSignature(
            FirstPurchaseUnsigned.Replace("\"license_id\": null", "\"license_id\": \"lic-1\""));

        var purchased = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<Purchased>().Subject;

        purchased.AppData["license_id"].Should().Be("lic-1");
    }

    [Fact]
    public async Task a_purchase_with_no_billing_period_has_no_term_end()
    {
        var body = PaddleTestHost.WithCheckoutSignature("""
            {"event_type":"transaction.completed","data":{"id":"txn_1","origin":"api","subscription_id":null,
             "items":[{"price":{"id":"pri_pro"}}],"custom_data":{"subject":"user-1","plan":"pro"}}}
            """);

        var purchased = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<Purchased>().Subject;

        purchased.TermEndsAt.Should().BeNull();
        purchased.Refs.SubscriptionId.Should().BeNull("a one-off purchase has no subscription");
    }

    [Theory]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_1","origin":"web"}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_1","origin":"web","custom_data":null}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_1","origin":"web","custom_data":{"plan":"pro"}}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_1","origin":"web","custom_data":{"subject":"user-1"}}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_1","origin":"web","custom_data":{"subject":"","plan":"pro"}}}""")]
    public async Task a_transaction_that_did_not_come_from_one_of_the_apps_checkouts_raises_nothing(string body)
    {
        (await PaddleTestHost.SignalFor(body)).Should().BeNull();
    }

    // ── Renewals ──────────────────────────────────────────────────────────────

    // A recurring renewal charge, as Paddle sends it: the event is a transaction, so `id` is the
    // transaction and the subscription it renews is `subscription_id`.
    private const string Renewal = """
        {
          "event_type": "transaction.completed",
          "data": {
            "id": "txn_renewal_1",
            "status": "completed",
            "customer_id": "ctm_1",
            "subscription_id": "sub_1",
            "origin": "subscription_recurring",
            "billing_period": { "starts_at": "2026-09-01T00:00:00Z", "ends_at": "2027-09-01T00:00:00Z" }
          }
        }
        """;

    [Fact]
    public async Task a_recurring_charge_raises_renewed_with_the_new_period_end()
    {
        var signal = await PaddleTestHost.SignalFor(Renewal);

        var renewed = signal.Should().BeOfType<Renewed>().Subject;
        renewed.PeriodEndsAt.Should().Be(DateTimeOffset.Parse("2027-09-01T00:00:00Z"));
        renewed.Refs.Should().Be(new PaymentRefs("txn_renewal_1", "sub_1", "ctm_1"));
    }

    [Fact]
    public async Task a_recurring_charge_is_never_mistaken_for_a_purchase_even_when_it_carries_custom_data()
    {
        var body = Renewal.Replace(
            "\"billing_period\"",
            "\"custom_data\": { \"subject\": \"user-1\", \"plan\": \"pro\" }, \"billing_period\"");

        (await PaddleTestHost.SignalFor(body)).Should().BeOfType<Renewed>();
    }

    [Theory]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_2","origin":"subscription_recurring","billing_period":{"ends_at":"2027-01-01T00:00:00Z"}}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_2","origin":"subscription_recurring","subscription_id":null,"billing_period":{"ends_at":"2027-01-01T00:00:00Z"}}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_2","origin":"subscription_recurring","subscription_id":"sub_1"}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_2","origin":"subscription_recurring","subscription_id":"sub_1","billing_period":null}}""")]
    [InlineData("""{"event_type":"transaction.completed","data":{"id":"txn_2","origin":"subscription_recurring","subscription_id":"sub_1","billing_period":{"ends_at":"not a date"}}}""")]
    public async Task a_recurring_charge_missing_its_subscription_or_period_raises_nothing(string body)
    {
        (await PaddleTestHost.SignalFor(body)).Should().BeNull();
    }

    // ── Subscriptions ─────────────────────────────────────────────────────────

    private static string SubscriptionUpdatedWithNothingScheduled(string status) =>
        $$$"""{"event_type":"subscription.updated","data":{"id":"sub_1","status":"{{{status}}}","scheduled_change":null}}""";

    [Fact]
    public async Task a_scheduled_cancellation_raises_renewal_changed_to_not_renewing()
    {
        // How Paddle actually reports a customer switching renewal off: the subscription stays
        // active and carries a scheduled change. subscription.canceled comes a term later.
        var body = """
            {"event_type":"subscription.updated","data":{"id":"sub_1","status":"active","customer_id":"ctm_1",
             "scheduled_change":{"action":"cancel","effective_at":"2027-01-01T00:00:00Z"}}}
            """;

        var changed = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<RenewalChanged>().Subject;

        changed.WillRenew.Should().BeFalse();
        changed.Refs.Should().Be(new PaymentRefs(SubscriptionId: "sub_1", CustomerId: "ctm_1"));
    }

    [Fact]
    public async Task clearing_a_scheduled_cancellation_raises_renewal_changed_to_renewing()
    {
        var body = """{"event_type":"subscription.updated","data":{"id":"sub_1","status":"active","scheduled_change":null}}""";

        var changed = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<RenewalChanged>().Subject;

        changed.WillRenew.Should().BeTrue();
    }

    [Theory]
    [InlineData("active")]
    [InlineData("trialing")]
    public async Task an_active_or_trialing_subscription_with_nothing_scheduled_renews(string status)
    {
        var body = SubscriptionUpdatedWithNothingScheduled(status);

        var changed = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<RenewalChanged>().Subject;

        changed.WillRenew.Should().BeTrue();
    }

    // Paddle's update for a subscription cancelled at once carries no scheduled change, and arrives at the
    // same instant as subscription.canceled: it must not say "renews" just after Ended.
    [Theory]
    [InlineData("canceled")]
    [InlineData("paused")]
    [InlineData("past_due")]
    public async Task a_cancelled_paused_or_past_due_subscription_does_not_renew(string status)
    {
        var body = SubscriptionUpdatedWithNothingScheduled(status);

        var changed = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<RenewalChanged>().Subject;

        changed.WillRenew.Should().BeFalse();
    }

    [Fact]
    public async Task a_scheduled_pause_raises_renewal_changed_to_not_renewing()
    {
        var body = """
            {"event_type":"subscription.updated","data":{"id":"sub_1","status":"active",
             "scheduled_change":{"action":"pause","effective_at":"2027-01-01T00:00:00Z"}}}
            """;

        var changed = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<RenewalChanged>().Subject;

        changed.WillRenew.Should().BeFalse();
    }

    [Fact]
    public async Task a_paused_subscription_with_a_resume_scheduled_does_not_renew_until_it_is_active()
    {
        var body = """
            {"event_type":"subscription.updated","data":{"id":"sub_1","status":"paused",
             "scheduled_change":{"action":"resume","effective_at":"2027-01-01T00:00:00Z"}}}
            """;

        var changed = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<RenewalChanged>().Subject;

        changed.WillRenew.Should().BeFalse();
    }

    [Fact]
    public async Task a_subscription_update_naming_no_status_does_not_renew()
    {
        var body = """{"event_type":"subscription.updated","data":{"id":"sub_1","scheduled_change":null}}""";

        var changed = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<RenewalChanged>().Subject;

        changed.WillRenew.Should().BeFalse();
    }

    [Fact]
    public async Task a_subscription_update_with_no_id_raises_nothing()
    {
        (await PaddleTestHost.SignalFor("""{"event_type":"subscription.updated","data":{"status":"active"}}""")).Should().BeNull();
    }

    [Fact]
    public async Task a_cancelled_subscription_raises_ended()
    {
        var body = """{"event_type":"subscription.canceled","data":{"id":"sub_1","status":"canceled"}}""";

        var ended = (await PaddleTestHost.SignalFor(body)).Should().BeOfType<Ended>().Subject;

        ended.Refs.SubscriptionId.Should().Be("sub_1");
    }

    [Fact]
    public async Task a_cancellation_with_no_subscription_id_raises_nothing()
    {
        (await PaddleTestHost.SignalFor("""{"event_type":"subscription.canceled"}""")).Should().BeNull();
    }

    // ── Refunds and chargebacks ───────────────────────────────────────────────

    private static string Adjustment(string action, string? type, string status, string? transactionId = "txn_1") =>
        $$"""
        {
          "event_type": "adjustment.updated",
          "data": {
            "id": "adj_1",
            "action": "{{action}}",
            {{(type is null ? "" : $"\"type\": \"{type}\",")}}
            "status": "{{status}}",
            {{(transactionId is null ? "" : $"\"transaction_id\": \"{transactionId}\",")}}
            "subscription_id": "sub_1",
            "customer_id": "ctm_1"
          }
        }
        """;

    [Fact]
    public async Task an_approved_full_refund_raises_refunded()
    {
        var signal = await PaddleTestHost.SignalFor(Adjustment("refund", "full", "approved"));

        signal.Should().BeOfType<Refunded>().Which.Refs.Should().Be(
            new PaymentRefs("txn_1", "sub_1", "ctm_1", "adj_1"));
    }

    [Fact]
    public async Task a_refund_waits_for_paddle_to_approve_it()
    {
        // Refunds are created pending approval, and Paddle can still reject one.
        (await PaddleTestHost.SignalFor(Adjustment("refund", "full", "pending_approval"))).Should().BeNull();
    }

    [Fact]
    public async Task a_partial_refund_raises_nothing()
    {
        (await PaddleTestHost.SignalFor(Adjustment("refund", "partial", "approved"))).Should().BeNull();
    }

    [Fact]
    public async Task a_chargeback_that_names_no_type_raises_charged_back()
    {
        (await PaddleTestHost.SignalFor(Adjustment("chargeback", null, "approved"))).Should().BeOfType<ChargedBack>();
    }

    [Fact]
    public async Task a_chargeback_marked_partial_raises_nothing()
    {
        (await PaddleTestHost.SignalFor(Adjustment("chargeback", "partial", "approved"))).Should().BeNull();
    }

    [Fact]
    public async Task a_chargeback_paddle_won_raises_chargeback_reversed()
    {
        (await PaddleTestHost.SignalFor(Adjustment("chargeback_reverse", null, "approved"))).Should().BeOfType<ChargebackReversed>();
    }

    [Fact]
    public async Task an_adjustment_created_event_is_read_the_same_as_an_updated_one()
    {
        // Chargebacks never wait on approval: Paddle creates them already approved.
        var body = Adjustment("chargeback", "full", "approved").Replace("adjustment.updated", "adjustment.created");

        (await PaddleTestHost.SignalFor(body)).Should().BeOfType<ChargedBack>();
    }

    [Fact]
    public async Task a_credit_raises_nothing()
    {
        (await PaddleTestHost.SignalFor(Adjustment("credit", "full", "approved"))).Should().BeNull();
    }

    [Fact]
    public async Task an_adjustment_with_no_transaction_id_raises_nothing()
    {
        (await PaddleTestHost.SignalFor(Adjustment("refund", "full", "approved", transactionId: null))).Should().BeNull();
    }

    // ── Everything else ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("""{"event_type":"customer.created","data":{"id":"ctm_1"}}""")]
    [InlineData("""{"event_type":"transaction.completed"}""")]
    [InlineData("""{"event_type":"transaction.completed","data":"not an object"}""")]
    [InlineData("""{"data":{"id":"txn_1"}}""")]
    [InlineData("[]")]
    public async Task an_event_the_app_does_not_hear_about_is_accepted_and_raises_nothing(string body)
    {
        (await PaddleTestHost.SignalFor(body)).Should().BeNull();
    }

    [Fact]
    public async Task a_signed_body_that_is_not_json_is_acknowledged_rather_than_retried()
    {
        var outcome = await PaddleTestHost.WebhookProvider().ReadWebhookAsync(PaddleTestHost.Signed("not json"), PaddleTestHost.Now);

        outcome.IsRejected.Should().BeFalse();
        outcome.Signal.Should().BeNull();
    }

    public static TheoryData<string> MappedEventNames => new(PaddleEvents.MappedEvents);

    // The setup check tells a destination to subscribe to exactly these, so they must be what Read maps.
    [Theory]
    [MemberData(nameof(MappedEventNames))]
    public void every_event_the_setup_check_asks_for_is_one_the_reader_maps(string eventType)
    {
        using var document = System.Text.Json.JsonDocument.Parse($$$"""{"event_id":"evt_1","event_type":"{{{eventType}}}","data":{}}""");

        PaddleEvents.WhyIgnored(document.RootElement, PaddleTestHost.CheckoutSigningKey)
            .Should().NotEndWith("it is not an event PaySignal maps.");
    }

    // ── What the delivery log is told ─────────────────────────────────────────

    [Fact]
    public async Task a_mapped_event_names_its_id_type_and_time_for_the_delivery_log()
    {
        var outcome = await PaddleTestHost.WebhookProvider().ReadWebhookAsync(PaddleTestHost.Signed(FirstPurchase), PaddleTestHost.Now);

        outcome.EventId.Should().Be("evt_1");
        outcome.EventType.Should().Be("transaction.completed");
        outcome.OccurredAt.Should().Be(DateTimeOffset.Parse("2026-09-25T10:00:00.123456Z"));
    }

    [Fact]
    public async Task an_event_that_raises_nothing_still_names_itself_for_the_delivery_log()
    {
        var body = """{"event_id":"evt_5","event_type":"customer.created","occurred_at":"2026-09-25T10:00:00Z","data":{"id":"ctm_1"}}""";

        var outcome = await PaddleTestHost.WebhookProvider().ReadWebhookAsync(PaddleTestHost.Signed(body), PaddleTestHost.Now);

        outcome.Signal.Should().BeNull();
        outcome.EventId.Should().Be("evt_5");
        outcome.EventType.Should().Be("customer.created");
        outcome.OccurredAt.Should().Be(DateTimeOffset.Parse("2026-09-25T10:00:00Z"));
    }

    [Fact]
    public async Task a_rejected_webhook_names_no_event_since_its_body_is_not_read()
    {
        var outcome = await PaddleTestHost.WebhookProvider()
            .ReadWebhookAsync(PaddleTestHost.Signed(FirstPurchase, secret: "someone-elses-secret"), PaddleTestHost.Now);

        outcome.EventId.Should().BeNull();
        outcome.EventType.Should().BeNull();
    }

    // ── Why an event raised nothing ───────────────────────────────────────────
    // Such an event is acknowledged, so its detail is the only thing that tells the person reading the
    // log why a purchase they made never reached the app.

    private static async Task<string?> DetailOfIgnored(string body)
    {
        var outcome = await PaddleTestHost.WebhookProvider().ReadWebhookAsync(PaddleTestHost.Signed(body), PaddleTestHost.Now);

        outcome.IsRejected.Should().BeFalse();
        outcome.Signal.Should().BeNull();
        return outcome.Detail;
    }

    [Fact]
    public async Task an_event_that_is_not_mapped_is_named_in_its_reason()
    {
        (await DetailOfIgnored("""{"event_id":"evt_5","event_type":"customer.created","data":{"id":"ctm_1"}}"""))
            .Should().Be("customer.created evt_5: it is not an event PaySignal maps.");
    }

    [Fact]
    public async Task a_transaction_with_no_checkout_data_says_it_did_not_come_from_a_paysignal_checkout()
    {
        var body = """{"event_id":"evt_6","event_type":"transaction.completed","data":{"id":"txn_1","origin":"web","custom_data":{"subject":"user-1"}}}""";

        var detail = await DetailOfIgnored(body);

        detail.Should().Be(
            "transaction.completed evt_6: its custom_data does not carry both subject and plan, so it did not come from a PaySignal checkout.");
        detail.Should().NotContain("user-1", "the reason names the event, never anything the buyer supplied");
    }

    [Fact]
    public async Task a_renewal_missing_what_it_needs_says_so()
    {
        var body = """{"event_id":"evt_7","event_type":"transaction.completed","data":{"id":"txn_2","origin":"subscription_recurring"}}""";

        (await DetailOfIgnored(body)).Should().Be(
            "transaction.completed evt_7: a renewal that names no subscription_id or no billing_period.ends_at.");
    }

    [Fact]
    public async Task a_subscription_event_with_no_id_says_so()
    {
        (await DetailOfIgnored("""{"event_id":"evt_8","event_type":"subscription.updated","data":{"status":"active"}}"""))
            .Should().Be("subscription.updated evt_8: it names no subscription id.");
    }

    [Fact]
    public async Task an_adjustment_that_is_not_final_names_its_status_action_and_type()
    {
        (await DetailOfIgnored(Adjustment("refund", "full", "pending_approval"))).Should().Be(
            "adjustment.updated (no event_id): it is not an approved full refund, chargeback or chargeback reversal, "
            + "or it lacks an id (status pending_approval, action refund, type full).");
    }

    [Fact]
    public async Task an_adjustment_naming_no_type_says_none()
    {
        (await DetailOfIgnored(Adjustment("credit", null, "approved"))).Should().EndWith(
            "(status approved, action credit, type none).");
    }

    [Fact]
    public async Task an_event_with_no_data_object_says_so()
    {
        (await DetailOfIgnored("""{"event_id":"evt_9","event_type":"transaction.completed"}"""))
            .Should().Be("transaction.completed evt_9: it has no data object.");
    }

    [Fact]
    public async Task a_body_with_no_event_type_or_id_is_still_described()
    {
        (await DetailOfIgnored("""{"data":{"id":"txn_1"}}""")).Should().Be(
            "(no event_type) (no event_id): it is not an event PaySignal maps.");
    }

    [Fact]
    public async Task a_signed_body_that_is_not_json_says_so()
    {
        (await DetailOfIgnored("not json")).Should().Be("the body is signed but is not JSON, so nothing in it can be acted on.");
    }

    [Fact]
    public async Task an_event_that_raises_a_signal_has_no_reason()
    {
        var outcome = await PaddleTestHost.WebhookProvider().ReadWebhookAsync(PaddleTestHost.Signed(FirstPurchase), PaddleTestHost.Now);

        outcome.Signal.Should().NotBeNull();
        outcome.Detail.Should().BeNull();
    }

    // ── Verification ──────────────────────────────────────────────────────────

    private static async Task<WebhookOutcome> Read(WebhookRequest request, Action<PaddleOptions>? configure = null) =>
        await PaddleTestHost.WebhookProvider(configure).ReadWebhookAsync(request, PaddleTestHost.Now);

    [Fact]
    public async Task an_unsigned_webhook_is_rejected()
    {
        var outcome = await Read(new WebhookRequest(FirstPurchase, []));

        outcome.Rejection.Should().Be(WebhookRejection.NoSignature);
        outcome.Signal.Should().BeNull();
    }

    [Fact]
    public async Task a_webhook_signed_with_the_wrong_secret_is_rejected_as_a_mismatch()
    {
        var outcome = await Read(PaddleTestHost.Signed(FirstPurchase, secret: "someone-elses-secret"));

        outcome.Rejection.Should().Be(WebhookRejection.Mismatch);
    }

    [Fact]
    public async Task a_webhook_signed_too_long_ago_is_rejected_as_stale()
    {
        var outcome = await Read(PaddleTestHost.Signed(FirstPurchase, PaddleTestHost.Now.AddSeconds(-60)));

        outcome.Rejection.Should().Be(WebhookRejection.Stale);
    }

    [Fact]
    public async Task the_tolerance_is_a_setting()
    {
        var sixtySecondsOld = PaddleTestHost.Signed(FirstPurchase, PaddleTestHost.Now.AddSeconds(-60));

        var outcome = await Read(sixtySecondsOld, o => o.WebhookToleranceSeconds = 300);

        outcome.IsRejected.Should().BeFalse();
    }

    [Fact]
    public async Task a_header_with_no_timestamp_is_rejected_as_malformed()
    {
        var outcome = await Read(new WebhookRequest(FirstPurchase, [new("Paddle-Signature", "h1=abcd")]));

        outcome.Rejection.Should().Be(WebhookRejection.Malformed);
    }

    [Fact]
    public async Task every_webhook_is_rejected_while_no_secret_is_configured()
    {
        var outcome = await Read(PaddleTestHost.Signed(FirstPurchase), o => o.WebhookSecret = null);

        outcome.Rejection.Should().Be(WebhookRejection.SecretNotConfigured);
    }

    [Fact]
    public async Task the_reason_for_a_rejection_never_carries_the_signature_or_the_body()
    {
        var request = PaddleTestHost.Signed(FirstPurchase, secret: "someone-elses-secret");

        var outcome = await Read(request);

        outcome.Detail.Should().NotBeNullOrWhiteSpace();
        outcome.Detail.Should().NotContain(request.Header("Paddle-Signature")!);
        outcome.Detail.Should().NotContain("user-1");
    }
}
