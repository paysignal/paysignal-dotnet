using System.Net;
using FluentAssertions;
using PaySignal.Stripe;
using PaySignal.Tests.Stripe.TestSupport;

namespace PaySignal.Tests.Stripe;

public class StripeProviderCallsTests
{
    private const string OneTimePrice = """{"id":"price_once","object":"price","recurring":null}""";
    private const string MonthlyPrice = """{"id":"price_monthly","object":"price","recurring":{"interval":"month"}}""";
    private const string Session = """{"id":"cs_test_1","object":"checkout.session","url":"https://checkout.stripe.com/c/pay/cs_test_1"}""";
    private static readonly Uri ReturnUrl = new("https://app.example.com/billing/done");

    private static CheckoutRequest Request(string price = "price_once", IReadOnlyDictionary<string, string>? appData = null) =>
        new(price, "user-42", "professional", appData ?? new Dictionary<string, string> { ["account_id"] = "acc-7" }, ReturnUrl,
            new Uri("https://app.example.com/pricing"));

    private static StripeHttp CheckoutHttp(string priceId = "price_once", string price = OneTimePrice) => new StripeHttp()
        .On($"GET /v1/prices/{priceId}", price)
        .On("POST /v1/checkout/sessions", Session);

    [Fact]
    public async Task a_one_time_price_opens_a_payment_session_that_always_makes_a_customer()
    {
        var http = CheckoutHttp();

        var session = await StripeTestHost.Provider(http).CreateCheckoutAsync(Request());

        session.Should().Be(new CheckoutSession("cs_test_1", "https://checkout.stripe.com/c/pay/cs_test_1"));
        http.Lines.Should().Equal("GET /v1/prices/price_once", "POST /v1/checkout/sessions");
        var form = http.Requests[1].Form;
        form["mode"].Should().Be("payment");
        form["line_items[0][price]"].Should().Be("price_once");
        form["line_items[0][quantity]"].Should().Be("1");
        form["client_reference_id"].Should().Be("user-42");
        form["customer_creation"].Should().Be("always");
        form["cancel_url"].Should().Be("https://app.example.com/pricing");
    }

    [Fact]
    public async Task a_recurring_price_opens_a_subscription_session()
    {
        var http = CheckoutHttp("price_monthly", MonthlyPrice);

        await StripeTestHost.Provider(http).CreateCheckoutAsync(Request("price_monthly"));

        var form = http.Requests[1].Form;
        form["mode"].Should().Be("subscription");
        form.Should().NotContainKey("customer_creation", "a subscription always has a customer");
    }

    [Fact]
    public async Task the_discount_the_app_gives_is_applied_to_the_session_as_its_coupon()
    {
        var http = CheckoutHttp();

        await StripeTestHost.Provider(http).CreateCheckoutAsync(Request() with { DiscountId = "LAUNCH" });

        http.Requests[1].Form["discounts[0][coupon]"].Should().Be("LAUNCH");
    }

    [Fact]
    public async Task a_session_gets_no_discount_when_the_app_gives_none()
    {
        var http = CheckoutHttp();

        await StripeTestHost.Provider(http).CreateCheckoutAsync(Request());

        http.Requests[1].Form.Keys.Should().NotContain(key => key.StartsWith("discounts"));
    }

    [Fact]
    public async Task the_metadata_carries_the_subject_the_item_the_app_data_and_a_signature_over_them_and_the_price()
    {
        var http = CheckoutHttp();

        await StripeTestHost.Provider(http).CreateCheckoutAsync(Request());

        var form = http.Requests[1].Form;
        form["metadata[subject]"].Should().Be("user-42");
        form["metadata[item]"].Should().Be("professional");
        form["metadata[account_id]"].Should().Be("acc-7");
        CheckoutSignature.Verifies(
                form["metadata[signature]"], StripeTestHost.CheckoutSigningKey, "price_once", "user-42", "professional",
                new Dictionary<string, string> { ["account_id"] = "acc-7" })
            .Should().BeTrue();
    }

    [Theory]
    [InlineData("https://app.example.com/billing/done", "https://app.example.com/billing/done?_ptxn={CHECKOUT_SESSION_ID}")]
    [InlineData("https://app.example.com/done?plan=pro", "https://app.example.com/done?plan=pro&_ptxn={CHECKOUT_SESSION_ID}")]
    [InlineData("https://app.example.com/done#paid", "https://app.example.com/done?_ptxn={CHECKOUT_SESSION_ID}#paid")]
    public void the_return_url_gets_the_session_id_placeholder_with_its_braces_as_they_are(string returnUrl, string expected) =>
        StripeProvider.SuccessUrlOf(new Uri(returnUrl)).Should().Be(expected);

    [Fact]
    public async Task the_success_url_reaches_stripe_with_its_braces_unescaped()
    {
        var http = CheckoutHttp();

        await StripeTestHost.Provider(http).CreateCheckoutAsync(Request());

        http.Requests[1].Form["success_url"].Should().Be("https://app.example.com/billing/done?_ptxn={CHECKOUT_SESSION_ID}");
    }

    [Fact]
    public async Task checkout_refuses_to_start_without_a_signing_key_and_asks_stripe_nothing()
    {
        var http = new StripeHttp();

        var act = () => StripeTestHost.Provider(http, options => options.CheckoutSigningKey = null).CreateCheckoutAsync(Request());

        (await act.Should().ThrowAsync<PaySignalException>()).Which.Message.Should().Contain("CheckoutSigningKey");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task checkout_refuses_to_start_without_a_return_url_which_stripes_page_needs()
    {
        var http = new StripeHttp();

        var act = () => StripeTestHost.Provider(http).CreateCheckoutAsync(Request() with { ReturnUrl = null });

        (await act.Should().ThrowAsync<PaySignalException>()).Which.Message.Should().Contain("ReturnUrl");
        http.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("subject")]
    [InlineData("item")]
    [InlineData("signature")]
    public async Task an_app_data_key_paysignal_stamps_itself_is_refused(string key)
    {
        var act = () => StripeTestHost.Provider(new StripeHttp()).CreateCheckoutAsync(Request(appData: new Dictionary<string, string> { [key] = "x" }));

        await act.Should().ThrowAsync<ArgumentException>().WithMessage($"*'{key}' is reserved*");
    }

    [Theory]
    [InlineData("plan[tier]")]
    [InlineData("a]")]
    public async Task an_app_data_key_with_a_bracket_is_refused_since_stripe_reads_it_as_nesting(string key)
    {
        var http = new StripeHttp();

        var act = () => StripeTestHost.Provider(http).CreateCheckoutAsync(Request(appData: new Dictionary<string, string> { [key] = "x" }));

        await act.Should().ThrowAsync<ArgumentException>().WithMessage("*can't contain [ or ]*");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task an_empty_app_data_value_is_sent_and_signed_as_it_is_since_stripe_keeps_it()
    {
        var http = CheckoutHttp();

        await StripeTestHost.Provider(http).CreateCheckoutAsync(Request(appData: new Dictionary<string, string> { ["note"] = "" }));

        var form = http.Requests[1].Form;
        form["metadata[note]"].Should().BeEmpty();
        CheckoutSignature.Verifies(
                form["metadata[signature]"], StripeTestHost.CheckoutSigningKey, "price_once", "user-42", "professional",
                new Dictionary<string, string> { ["note"] = "" })
            .Should().BeTrue();
    }

    [Fact]
    public async Task the_portal_opens_for_the_customer_and_returns_where_the_app_says()
    {
        var http = new StripeHttp().On("POST /v1/billing_portal/sessions", """{"id":"bps_1","url":"https://billing.stripe.com/p/session/test_1"}""");

        var url = await StripeTestHost.Provider(http).CreatePortalSessionAsync(
            new PortalRequest("cus_1", ["sub_1"], new Uri("https://app.example.com/account")));

        url.Should().Be(new Uri("https://billing.stripe.com/p/session/test_1"));
        http.Requests.Single().Form.Should().Equal(new Dictionary<string, string>
        {
            ["customer"] = "cus_1",
            ["return_url"] = "https://app.example.com/account",
        });
    }

    [Fact]
    public async Task a_portal_session_with_no_url_is_an_error()
    {
        var http = new StripeHttp().On("POST /v1/billing_portal/sessions", """{"id":"bps_1"}""");

        var act = () => StripeTestHost.Provider(http).CreatePortalSessionAsync(new PortalRequest("cus_1"));

        await act.Should().ThrowAsync<PaySignalException>().WithMessage("*portal URL*");
    }

    [Fact]
    public async Task cancelling_reads_the_subscription_then_deletes_it()
    {
        var http = new StripeHttp()
            .On("GET /v1/subscriptions/sub_1", """{"id":"sub_1","status":"active"}""")
            .On("DELETE /v1/subscriptions/sub_1", """{"id":"sub_1","status":"canceled"}""");

        await StripeTestHost.Provider(http).CancelSubscriptionAsync("sub_1");

        http.Lines.Should().Equal("GET /v1/subscriptions/sub_1", "DELETE /v1/subscriptions/sub_1");
    }

    [Theory]
    [InlineData("canceled")]
    [InlineData("incomplete_expired")]
    public async Task a_subscription_that_has_ended_is_left_alone(string status)
    {
        var http = new StripeHttp().On("GET /v1/subscriptions/sub_1", $$"""{"id":"sub_1","status":"{{status}}"}""");

        await StripeTestHost.Provider(http).CancelSubscriptionAsync("sub_1");

        http.Lines.Should().Equal("GET /v1/subscriptions/sub_1");
    }

    [Fact]
    public async Task a_refusal_names_the_call_the_status_and_for_a_restricted_key_the_permission()
    {
        var http = new StripeHttp().On("GET /v1/subscriptions/sub_1", HttpStatusCode.Forbidden,
            """{"error":{"message":"The provided key 'rk_test_51abc***xyz' does not have the required permissions for this endpoint.","type":"invalid_request_error"}}""");

        var act = () => StripeTestHost.Provider(http).CancelSubscriptionAsync("sub_1");

        var message = (await act.Should().ThrowAsync<PaySignalException>()).Which.Message;
        message.Should().Contain("read subscription sub_1").And.Contain("403").And.Contain("Subscriptions: Read").And.Contain("test-mode key");
        message.Should().NotContain("rk_test_51abc", "a key Stripe quotes back is never repeated");
    }

    [Fact]
    public async Task an_invalid_key_is_named_as_such_and_never_repeated()
    {
        var http = new StripeHttp().On("GET /v1/prices/price_once", HttpStatusCode.Unauthorized,
            $$$"""{"error":{"message":"Invalid API Key provided: {{{StripeTestHost.SecretKey}}}","type":"invalid_request_error"}}""");

        var act = () => StripeTestHost.Provider(http).CreateCheckoutAsync(Request());

        var message = (await act.Should().ThrowAsync<PaySignalException>()).Which.Message;
        message.Should().Contain("401").And.Contain("not a valid key");
        message.Should().NotContain(StripeTestHost.SecretKey);
    }

    [Fact]
    public async Task without_a_secret_key_nothing_is_sent()
    {
        var http = new StripeHttp();

        var act = () => StripeTestHost.Provider(http, options => options.SecretKey = null).CancelSubscriptionAsync("sub_1");

        (await act.Should().ThrowAsync<PaySignalException>()).Which.Message.Should().Contain("SecretKey setting is empty");
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public void a_long_reply_is_cut_in_the_message()
    {
        var excerpt = StripeApiClient.Excerpt(new string('x', 5000));

        excerpt.Should().StartWith(new string('x', StripeApiClient.MaxReplyInMessage)).And.EndWith("(cut at 2048 of 5000 characters)");
    }

    [Fact]
    public async Task a_list_pages_by_the_last_id_until_stripe_has_no_more()
    {
        var http = new StripeHttp()
            .On("GET /v1/webhook_endpoints?limit=100", """{"object":"list","data":[{"id":"we_1"},{"id":"we_2"}],"has_more":true}""")
            .On("GET /v1/webhook_endpoints?limit=100&starting_after=we_2", """{"object":"list","data":[{"id":"we_3"}],"has_more":false}""");
        var api = new StripeApiClient(http, Microsoft.Extensions.Options.Options.Create(StripeTestHost.Options()));

        var list = await api.ListAsync("/v1/webhook_endpoints", [], "list the webhook endpoints", "Webhook Endpoints: Read", CancellationToken.None);

        list.Items.Select(item => item.GetProperty("id").GetString()).Should().Equal("we_1", "we_2", "we_3");
        list.Truncated.Should().BeFalse();
    }

    [Fact]
    public async Task a_list_that_always_has_more_stops_at_the_cap_and_says_it_was_cut()
    {
        var http = new StripeHttp().On("GET /v1/events?limit=100", """{"object":"list","data":[{"id":"evt_0"}],"has_more":true}""");
        for (var page = 0; page < StripeApiClient.MaxListPages; page++)
            http.On("GET /v1/events?limit=100&starting_after=evt_0", """{"object":"list","data":[{"id":"evt_0"}],"has_more":true}""");
        var api = new StripeApiClient(http, Microsoft.Extensions.Options.Options.Create(StripeTestHost.Options()));

        var list = await api.ListAsync("/v1/events", [], "list events", "Events: Read", CancellationToken.None);

        list.Truncated.Should().BeTrue();
        http.Requests.Should().HaveCount(StripeApiClient.MaxListPages);
    }
}
