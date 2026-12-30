using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using PaySignal.Tests.Paddle.TestSupport;
using PaySignal.Paddle;

namespace PaySignal.Tests.Paddle;

public class PaddleProviderCallsTests
{
    private static FakePaddleHttp Replying(HttpStatusCode status, string body) => new(status, body);

    private static FakePaddleHttp OkTransaction() =>
        Replying(HttpStatusCode.OK, """{"data":{"id":"txn-1"}}""");

    private static CheckoutRequest Checkout(
        IReadOnlyDictionary<string, string>? appData = null, Uri? returnUrl = null) =>
        new("pri_pro", "user-123", "professional", appData, returnUrl);

    private static JsonElement BodyOf(FakePaddleHttp.RecordedRequest request) =>
        JsonDocument.Parse(request.Body!).RootElement;

    // ── CreateCheckoutAsync ───────────────────────────────────────────────────

    [Fact]
    public async Task checkout_creates_a_transaction_for_the_price()
    {
        var http = OkTransaction();

        await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        http.Only.Method.Should().Be(HttpMethod.Post);
        http.Only.Path.Should().Be("/transactions");
        var item = BodyOf(http.Only).GetProperty("items")[0];
        item.GetProperty("price_id").GetString().Should().Be("pri_pro");
        item.GetProperty("quantity").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task checkout_stamps_the_subject_the_item_and_the_apps_own_data_into_custom_data()
    {
        var http = OkTransaction();
        var appData = new Dictionary<string, string> { ["account_id"] = "acct-1", ["product_id"] = "lpdf" };

        await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout(appData));

        var customData = BodyOf(http.Only).GetProperty("custom_data");
        customData.GetProperty("subject").GetString().Should().Be("user-123");
        customData.GetProperty("item").GetString().Should().Be("professional");
        customData.GetProperty("account_id").GetString().Should().Be("acct-1");
        customData.GetProperty("product_id").GetString().Should().Be("lpdf");
    }

    [Fact]
    public async Task checkout_signs_the_subject_the_item_the_apps_own_data_and_the_price_in_custom_data()
    {
        var http = OkTransaction();
        var appData = new Dictionary<string, string> { ["account_id"] = "acct-1", ["product_id"] = "lpdf" };

        await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout(appData));

        BodyOf(http.Only).GetProperty("custom_data").GetProperty("signature").GetString().Should().Be(
            CheckoutSignature.Sign(PaddleTestHost.CheckoutSigningKey, "pri_pro", "user-123", "professional", appData));
    }

    [Fact]
    public async Task checkout_refuses_to_start_without_a_signing_key_since_its_purchase_could_never_be_verified()
    {
        var http = OkTransaction();

        var create = () => PaddleTestHost.Provider(http, o => o.CheckoutSigningKey = " ").CreateCheckoutAsync(Checkout());

        await create.Should().ThrowAsync<PaySignalException>().WithMessage("*not configured*CheckoutSigningKey*");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task checkout_sends_no_key_the_app_did_not_give()
    {
        var http = OkTransaction();

        await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        http.Only.Body.Should().NotContain("license_id");
    }

    [Fact]
    public async Task checkout_sends_no_customer_because_paddle_ignores_one_sent_at_this_point()
    {
        var http = OkTransaction();

        await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        BodyOf(http.Only).TryGetProperty("customer", out _).Should().BeFalse();
    }

    [Fact]
    public async Task checkout_applies_the_discount_the_app_gives_to_the_transaction()
    {
        var http = OkTransaction();

        await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout() with { DiscountId = "dsc_launch" });

        BodyOf(http.Only).GetProperty("discount_id").GetString().Should().Be("dsc_launch");
    }

    [Fact]
    public async Task checkout_sends_no_discount_when_the_app_gives_none()
    {
        var http = OkTransaction();

        await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        BodyOf(http.Only).TryGetProperty("discount_id", out _).Should().BeFalse();
    }

    [Fact]
    public async Task checkout_signs_the_same_with_a_discount_as_without_one()
    {
        var plain = OkTransaction();
        var discounted = OkTransaction();

        await PaddleTestHost.Provider(plain).CreateCheckoutAsync(Checkout());
        await PaddleTestHost.Provider(discounted).CreateCheckoutAsync(Checkout() with { DiscountId = "dsc_launch" });

        BodyOf(discounted.Only).GetProperty("custom_data").GetProperty("signature").GetString()
            .Should().Be(BodyOf(plain.Only).GetProperty("custom_data").GetProperty("signature").GetString());
    }

    [Fact]
    public async Task checkout_returns_the_transaction_and_the_url_paddle_supplied()
    {
        var http = Replying(HttpStatusCode.OK,
            """{"data":{"id":"txn-1","checkout":{"url":"https://pay.paddle.test/txn-1"}}}""");

        var session = await PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        session.Should().Be(new CheckoutSession("txn-1", "https://pay.paddle.test/txn-1"));
    }

    // No default payment link on the account: the app reports it rather than redirecting to a
    // URL built from a host it guessed.
    [Fact]
    public async Task checkout_returns_a_null_url_when_paddle_supplied_none()
    {
        var session = await PaddleTestHost.Provider(OkTransaction()).CreateCheckoutAsync(Checkout());

        session.CheckoutUrl.Should().BeNull();
    }

    // Paddle accepts checkout.settings.success_url on a transaction and drops it; the checkout page sends the
    // buyer back itself.
    [Fact]
    public async Task checkout_sends_no_return_url_because_paddle_drops_it()
    {
        var http = OkTransaction();
        var returnUrl = new Uri("https://app.example.com/activate");

        await PaddleTestHost.Provider(http, o => o.CheckoutUrl = "https://checkout.example.com")
            .CreateCheckoutAsync(Checkout(returnUrl: returnUrl));

        var checkout = BodyOf(http.Only).GetProperty("checkout");
        checkout.EnumerateObject().Select(property => property.Name).Should().Equal("url");
    }

    [Fact]
    public async Task checkout_sends_the_configured_checkout_host_as_the_transactions_checkout_url()
    {
        var http = OkTransaction();

        await PaddleTestHost.Provider(http, o => o.CheckoutUrl = "https://checkout.example.com")
            .CreateCheckoutAsync(Checkout());

        BodyOf(http.Only).GetProperty("checkout").GetProperty("url").GetString()
            .Should().Be("https://checkout.example.com");
    }

    [Fact]
    public async Task checkout_sends_no_checkout_object_when_no_checkout_host_is_configured()
    {
        var http = OkTransaction();

        await PaddleTestHost.Provider(http)
            .CreateCheckoutAsync(Checkout(returnUrl: new Uri("https://app.example.com/activate")));

        BodyOf(http.Only).TryGetProperty("checkout", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("subject")]
    [InlineData("item")]
    [InlineData("signature")]
    public async Task checkout_refuses_app_data_using_a_key_paysignal_stamps_itself(string key)
    {
        var http = OkTransaction();
        var appData = new Dictionary<string, string> { [key] = "spoofed" };

        var create = () => PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout(appData));

        await create.Should().ThrowAsync<ArgumentException>().WithMessage($"*'{key}' is reserved*");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task checkout_says_so_when_paddle_is_not_configured()
    {
        var http = OkTransaction();

        var create = () => PaddleTestHost.Provider(http, o => o.ApiKey = null).CreateCheckoutAsync(Checkout());

        await create.Should().ThrowAsync<PaySignalException>().WithMessage("*not configured*ApiKey*");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task a_refusal_keeps_no_more_than_2_KB_of_paddles_reply()
    {
        var reply = """{"error":{"detail":"%"}}""".Replace("%", new string('x', 10_000), StringComparison.Ordinal);
        var http = Replying(HttpStatusCode.BadRequest, reply);

        var create = () => PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        var message = (await create.Should().ThrowAsync<PaySignalException>()).Which.Message;
        message.Should().EndWith($"— {reply[..2048]}… (cut at 2048 of {reply.Length} characters)");
    }

    [Fact]
    public async Task checkout_reports_what_paddle_said_when_it_refuses()
    {
        var http = Replying(HttpStatusCode.BadRequest, """{"error":{"code":"invalid_field"}}""");

        var create = () => PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        await create.Should().ThrowAsync<PaySignalException>().WithMessage("*400*invalid_field*");
    }

    // ── Which environment a refusal came from ────────────────────────────────
    // A 403 comes both from a key for the other environment and from a key without the permission,
    // so the message names the host, and says when the key and the host disagree.

    private const string Forbidden = """{"error":{"code":"forbidden"}}""";

    private static async Task<string> RefusalFor(
        HttpStatusCode status, string host, string apiKey)
    {
        var http = new FakePaddleHttp(status, Forbidden, host);

        var create = () => PaddleTestHost.Provider(http, o => o.ApiKey = apiKey).CreateCheckoutAsync(Checkout());

        return (await create.Should().ThrowAsync<PaySignalException>()).Which.Message;
    }

    [Fact]
    public async Task a_refusal_names_the_host_it_came_from()
    {
        (await RefusalFor(HttpStatusCode.BadRequest, "https://paddle.test", "key")).Should().Be(
            "Paddle refused to create a transaction at paddle.test: 400 BadRequest — " + Forbidden);
    }

    [Fact]
    public async Task a_forbidden_reply_to_a_sandbox_key_sent_to_the_live_api_says_the_environments_differ()
    {
        var message = await RefusalFor(HttpStatusCode.Forbidden, "https://api.paddle.com", "pdl_sdbx_apikey_secretpart");

        message.Should().Be(
            "Paddle refused to create a transaction at api.paddle.com "
            + "(the ApiKey is a sandbox key, but ApiUrl is not the sandbox API): 403 Forbidden"
            + ", which usually means the API key lacks the permission for this call (transaction.write) — " + Forbidden);
        message.Should().NotContain("secretpart", "the message reads the key and never repeats it");
    }

    [Fact]
    public async Task an_unauthorized_reply_to_a_live_key_sent_to_the_sandbox_says_the_environments_differ()
    {
        (await RefusalFor(HttpStatusCode.Unauthorized, "https://sandbox-api.paddle.com", "pdl_live_apikey_x")).Should().Be(
            "Paddle refused to create a transaction at sandbox-api.paddle.com "
            + "(the ApiKey is a live key, but ApiUrl is the sandbox API): 401 Unauthorized — " + Forbidden);
    }

    [Theory]
    [InlineData("https://sandbox-api.paddle.com", "pdl_sdbx_apikey_x")]
    [InlineData("https://api.paddle.com", "pdl_live_apikey_x")]
    [InlineData("https://api.paddle.com", "pdl_apikey_from_before_keys_were_marked")]
    public async Task a_forbidden_reply_says_nothing_about_environments_when_they_agree_or_cannot_be_told(
        string host, string apiKey)
    {
        (await RefusalFor(HttpStatusCode.Forbidden, host, apiKey)).Should().NotContain("(the ApiKey");
    }

    [Theory]
    [InlineData("create a transaction", "transaction.write")]
    [InlineData("open a customer portal session", "customer_portal_session.write")]
    [InlineData("read the transaction", "transaction.read")]
    [InlineData("read subscription sub_1", "subscription.read")]
    [InlineData("cancel subscription sub_1", "subscription.write")]
    public async Task a_forbidden_reply_names_the_permission_the_call_needs(string operation, string permission)
    {
        // Cancelling reads the subscription first, so for it the read succeeds and the write is refused.
        const string host = "https://sandbox-api.paddle.com";
        const string activeSubscription = """{"data":{"status":"active"}}""";
        var isCancel = operation.StartsWith("cancel", StringComparison.Ordinal);
        var http = isCancel
            ? new FakePaddleHttp(HttpStatusCode.OK, activeSubscription, host, writeStatusCode: HttpStatusCode.Forbidden)
            : new FakePaddleHttp(HttpStatusCode.Forbidden, Forbidden, host);
        var provider = PaddleTestHost.Provider(http, o => o.ApiKey = "pdl_sdbx_apikey_x");

        Func<Task> call = operation switch
        {
            "create a transaction" => () => provider.CreateCheckoutAsync(Checkout()),
            "open a customer portal session" => () => provider.CreatePortalSessionAsync(new PortalRequest("ctm_1")),
            "read the transaction" => () => provider.GetPurchaseAsync("txn-1"),
            _ => () => provider.CancelSubscriptionAsync("sub_1"),
        };

        (await call.Should().ThrowAsync<PaySignalException>()).Which.Message.Should().Be(
            $"Paddle refused to {operation} at sandbox-api.paddle.com: 403 Forbidden"
            + $", which usually means the API key lacks the permission for this call ({permission}) — "
            + (isCancel ? activeSubscription : Forbidden));
    }

    [Fact]
    public async Task a_refusal_other_than_403_does_not_talk_about_permissions()
    {
        (await RefusalFor(HttpStatusCode.Unauthorized, "https://sandbox-api.paddle.com", "pdl_sdbx_apikey_x"))
            .Should().NotContain("permission");
        (await RefusalFor(HttpStatusCode.NotFound, "https://sandbox-api.paddle.com", "pdl_sdbx_apikey_x"))
            .Should().NotContain("permission");
    }

    [Fact]
    public async Task only_a_401_or_403_is_explained_by_the_environments()
    {
        (await RefusalFor(HttpStatusCode.BadRequest, "https://api.paddle.com", "pdl_sdbx_apikey_x"))
            .Should().NotContain("(the ApiKey");
    }

    [Fact]
    public async Task checkout_throws_when_paddle_returns_no_transaction_id()
    {
        var http = Replying(HttpStatusCode.OK, """{"data":{}}""");

        var create = () => PaddleTestHost.Provider(http).CreateCheckoutAsync(Checkout());

        await create.Should().ThrowAsync<PaySignalException>().WithMessage("*transaction ID*");
    }

    // ── CreatePortalSessionAsync ──────────────────────────────────────────────

    private const string Overview = "https://paddle.test/cpl_1?action=overview&token=pga_1";

    private static readonly string PortalReply = PortalReplyWith(subscriptions: null);

    private static string SubscriptionPage(string subscriptionId) =>
        $"https://paddle.test/cpl_1?action=view_subscription&subscription_id={subscriptionId}&token=pga_1";

    // A portal session as Paddle answers one: the overview, and urls.subscriptions when given (as JSON).
    private static string PortalReplyWith(string? subscriptions)
    {
        var urls = new JsonObject { ["general"] = new JsonObject { ["overview"] = Overview } };
        if (subscriptions is not null)
            urls["subscriptions"] = JsonNode.Parse(subscriptions);

        return new JsonObject { ["data"] = new JsonObject { ["urls"] = urls } }.ToJsonString();
    }

    // The links Paddle sends for each subscription asked for, in its reply's shape.
    private static string PortalReplyFor(params string[] subscriptionIds) =>
        PortalReplyWith("[" + string.Join(",", subscriptionIds.Select(id => $$"""
            {
              "id": "{{id}}",
              "cancel_subscription": "https://paddle.test/cpl_1?action=cancel_subscription&subscription_id={{id}}&token=pga_1",
              "update_subscription_payment_method": "https://paddle.test/cpl_1?action=update_subscription_payment_method&subscription_id={{id}}&token=pga_1",
              "view_subscription": "{{SubscriptionPage(id)}}"
            }
            """)) + "]");

    [Fact]
    public async Task portal_session_without_subscriptions_returns_the_overview()
    {
        var http = Replying(HttpStatusCode.OK, PortalReply);

        var url = await PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1"));

        url.Should().Be(new Uri(Overview));
    }

    [Fact]
    public async Task portal_session_for_one_subscription_returns_that_subscriptions_page()
    {
        var http = Replying(HttpStatusCode.OK, PortalReplyFor("sub_1"));

        var url = await PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1", ["sub_1"]));

        url.Should().Be(new Uri(SubscriptionPage("sub_1")));
    }

    [Fact]
    public async Task portal_session_for_several_subscriptions_returns_the_overview()
    {
        var http = Replying(HttpStatusCode.OK, PortalReplyFor("sub_1", "sub_2"));

        var url = await PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1", ["sub_1", "sub_2"]));

        url.Should().Be(new Uri(Overview));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""[{"id":"sub_2","view_subscription":"https://paddle.test/cpl_1?action=view_subscription&subscription_id=sub_2"}]""")]
    [InlineData("""[{"id":"sub_1","cancel_subscription":"https://paddle.test/cpl_1?action=cancel_subscription&subscription_id=sub_1"}]""")]
    [InlineData("""[{"id":"sub_1","view_subscription":null}]""")]
    [InlineData("""[{"id":"sub_1","view_subscription":"not a link"}]""")]
    public async Task portal_session_for_one_subscription_returns_the_overview_when_paddle_sends_no_page_for_it(
        string? subscriptions)
    {
        var http = Replying(HttpStatusCode.OK, PortalReplyWith(subscriptions));

        var url = await PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1", ["sub_1"]));

        url.Should().Be(new Uri(Overview));
    }

    [Fact]
    public async Task portal_session_is_opened_on_the_subscriptions_it_is_given()
    {
        var http = Replying(HttpStatusCode.OK, PortalReply);

        await PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1", ["sub_1", "sub_2"]));

        http.Only.Method.Should().Be(HttpMethod.Post);
        http.Only.Path.Should().Be("/customers/ctm_1/portal-sessions");
        http.Only.Body.Should().Be("""{"subscription_ids":["sub_1","sub_2"]}""");
    }

    [Fact]
    public async Task portal_session_without_subscriptions_sends_an_empty_body()
    {
        var http = Replying(HttpStatusCode.OK, PortalReply);

        await PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1"));

        http.Only.Body.Should().Be("{}");
    }

    [Fact]
    public async Task portal_session_escapes_the_customer_id_in_the_path()
    {
        var http = Replying(HttpStatusCode.OK, PortalReply);

        await PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1/../x"));

        http.Only.Path.Should().Be("/customers/ctm_1%2F..%2Fx/portal-sessions");
    }

    [Fact]
    public async Task portal_session_throws_when_paddle_returns_no_url()
    {
        var http = Replying(HttpStatusCode.OK, """{"data":{"urls":{}}}""");

        var open = () => PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1"));

        await open.Should().ThrowAsync<PaySignalException>().WithMessage("*portal URL*");
    }

    [Fact]
    public async Task portal_session_throws_when_paddle_refuses()
    {
        var http = Replying(HttpStatusCode.NotFound, """{"error":{"code":"entity_not_found"}}""");

        var open = () => PaddleTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("ctm_1"));

        await open.Should().ThrowAsync<PaySignalException>().WithMessage("*404*");
    }

    // ── GetPurchaseAsync ──────────────────────────────────────────────────────

    private static string Transaction(string status, string customData) => $$"""
        {
          "data": {
            "id": "txn-1",
            "status": "{{status}}",
            "origin": "api",
            "subscription_id": "sub-1",
            "customer_id": "cust-1",
            "items": [ { "price": { "id": "pri_pro" }, "quantity": 1 } ],
            "custom_data": {{customData}}
          }
        }
        """;

    private const string OurCustomData =
        """{"subject":"user-123","item":"professional","account_id":"acct-1","product_id":"lpdf"}""";

    private const string YearlyPeriod = """{ "starts_at": "2026-11-05T00:00:00Z", "ends_at": "2027-11-05T00:00:00Z" }""";

    // One of the app's checkouts of a yearly price. Paddle makes its subscription about a second after taking
    // payment, so for most of the time the transaction is paid it names no subscription and no billing period.
    private static string OurYearlyTransaction(string status, bool subscriptionMade) =>
        PaddleTestHost.WithCheckoutSignature($$"""
            {
              "data": {
                "id": "txn-1",
                "status": "{{status}}",
                "origin": "web",
                "subscription_id": {{(subscriptionMade ? "\"sub-1\"" : "null")}},
                "billing_period": {{(subscriptionMade ? YearlyPeriod : "null")}},
                "customer_id": "cust-1",
                "items": [ { "price": { "id": "pri_pro", "billing_cycle": { "interval": "year", "frequency": 1 } }, "quantity": 1 } ],
                "custom_data": {{OurCustomData}}
              }
            }
            """);

    // One of the app's checkouts: its custom_data signed as CreateCheckoutAsync signs it.
    private static string OurTransaction(string status) =>
        PaddleTestHost.WithCheckoutSignature(Transaction(status, OurCustomData));

    [Fact]
    public async Task a_completed_transaction_of_ours_is_read_as_the_purchase_the_webhook_would_raise()
    {
        var http = Replying(HttpStatusCode.OK, OurTransaction("completed"));

        var lookup = await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        lookup.IsCompleted.Should().BeTrue();
        var purchase = lookup.Purchase.Should().NotBeNull().And.Subject.As<Purchased>();
        purchase.Subject.Should().Be("user-123");
        purchase.Item.Should().Be("professional");
        purchase.Refs.Should().Be(new PaymentRefs("txn-1", "sub-1", "cust-1"));
        purchase.AppData["account_id"].Should().Be("acct-1");
        purchase.PriceIds.Should().Equal("pri_pro");
        purchase.EventId.Should().BeNull("it was read, not delivered");
    }

    [Fact]
    public async Task a_transaction_read_by_id_takes_the_same_signature_check_as_the_webhook()
    {
        // The return page's fallback: an unsigned checkout must not pass here when the webhook refuses it.
        var http = Replying(HttpStatusCode.OK, Transaction("completed", OurCustomData));

        var lookup = await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        lookup.IsCompleted.Should().BeTrue();
        lookup.Purchase.Should().BeNull();
    }

    // Paid is when Paddle has taken payment, about a second before completed: the buyer can be back on the
    // return page in between.
    [Theory]
    [InlineData("paid")]
    [InlineData("completed")]
    public async Task a_one_off_purchase_paddle_has_taken_payment_for_is_reported_as_completed(string status)
    {
        var http = Replying(HttpStatusCode.OK, OurTransaction(status));

        var lookup = await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        lookup.IsCompleted.Should().BeTrue();
        lookup.Purchase.Should().NotBeNull();
    }

    [Fact]
    public async Task a_paid_checkout_of_a_recurring_price_counts_once_paddle_has_made_its_subscription()
    {
        var http = Replying(HttpStatusCode.OK, OurYearlyTransaction("paid", subscriptionMade: true));

        var lookup = await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        lookup.IsCompleted.Should().BeTrue();
        var purchase = lookup.Purchase.Should().NotBeNull().And.Subject.As<Purchased>();
        purchase.Refs.SubscriptionId.Should().Be("sub-1");
        purchase.TermEndsAt.Should().Be(DateTimeOffset.Parse("2027-11-05T00:00:00Z"));
    }

    // Read in that window, the purchase would name no subscription, and an app that saved it could never match
    // the subscription's later signals to it.
    [Fact]
    public async Task a_paid_checkout_of_a_recurring_price_is_not_completed_before_paddle_has_made_its_subscription()
    {
        var http = Replying(HttpStatusCode.OK, OurYearlyTransaction("paid", subscriptionMade: false));

        var lookup = await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        lookup.IsCompleted.Should().BeFalse();
        lookup.Purchase.Should().NotBeNull("it still says whose it is");
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("ready")]
    [InlineData("billed")]
    [InlineData("past_due")]
    [InlineData("canceled")]
    public async Task a_transaction_not_yet_paid_is_reported_as_not_completed_but_still_says_whose_it_is(string status)
    {
        // So the app can check it belongs to the caller before saying anything about it.
        var http = Replying(HttpStatusCode.OK, OurTransaction(status));

        var lookup = await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        lookup.IsCompleted.Should().BeFalse();
        lookup.Purchase.Should().NotBeNull();
    }

    [Fact]
    public async Task a_transaction_that_did_not_come_from_one_of_the_apps_checkouts_has_no_purchase()
    {
        var http = Replying(HttpStatusCode.OK, Transaction("completed", "null"));

        var lookup = await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        lookup.IsCompleted.Should().BeTrue();
        lookup.Purchase.Should().BeNull();
    }

    [Fact]
    public async Task reading_a_transaction_escapes_its_id_in_the_path()
    {
        var http = Replying(HttpStatusCode.OK, OurTransaction("completed"));

        await PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1/../secret");

        http.Only.Method.Should().Be(HttpMethod.Get);
        http.Only.Path.Should().Be("/transactions/txn-1%2F..%2Fsecret");
    }

    [Fact]
    public async Task reading_a_transaction_throws_when_paddle_refuses()
    {
        var http = Replying(HttpStatusCode.NotFound, """{"error":{"code":"entity_not_found"}}""");

        var read = () => PaddleTestHost.Provider(http).GetPurchaseAsync("txn-1");

        await read.Should().ThrowAsync<PaySignalException>().WithMessage("*404*");
    }

    // ── CancelSubscriptionAsync ───────────────────────────────────────────────

    [Fact]
    public async Task cancels_an_active_subscription_with_immediate_effect()
    {
        var http = Replying(HttpStatusCode.OK, """{"data":{"id":"sub_1","status":"active"}}""");

        await PaddleTestHost.Provider(http).CancelSubscriptionAsync("sub_1");

        http.Requests.Select(r => (r.Method, r.Path)).Should().Equal(
            (HttpMethod.Get, "/subscriptions/sub_1"),
            (HttpMethod.Post, "/subscriptions/sub_1/cancel"));
        http.Requests[1].Body.Should().Be("""{"effective_from":"immediately"}""");
    }

    [Fact]
    public async Task leaves_a_subscription_paddle_has_already_cancelled_alone()
    {
        // A redelivered webhook asks again, and Paddle rejects a cancel on a cancelled subscription.
        var http = Replying(HttpStatusCode.OK, """{"data":{"id":"sub_1","status":"canceled"}}""");

        await PaddleTestHost.Provider(http).CancelSubscriptionAsync("sub_1");

        http.Only.Method.Should().Be(HttpMethod.Get);
    }

    [Fact]
    public async Task cancelling_throws_when_paddle_refuses_the_call()
    {
        var http = Replying(HttpStatusCode.NotFound, """{"error":{"code":"entity_not_found"}}""");

        var cancel = () => PaddleTestHost.Provider(http).CancelSubscriptionAsync("sub_1");

        await cancel.Should().ThrowAsync<PaySignalException>();
    }

    [Fact]
    public async Task cancelling_throws_when_paddle_is_not_configured()
    {
        var http = Replying(HttpStatusCode.OK, """{"data":{"status":"active"}}""");

        var cancel = () => PaddleTestHost.Provider(http, o => o.ApiKey = null).CancelSubscriptionAsync("sub_1");

        await cancel.Should().ThrowAsync<PaySignalException>();
        http.Requests.Should().BeEmpty();
    }
}
