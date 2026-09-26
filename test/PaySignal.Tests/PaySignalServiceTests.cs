using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

public class PaySignalServiceTests
{
    private static readonly CheckoutRequest Checkout = new("pri_1", "user-1", "pro");

    private static IPaySignal ServiceFor(string? defaultProvider, params FakePaymentProvider[] providers)
    {
        var host = TestHost.Build(
            builder => builder.WithProviders(providers),
            settings: new KeyValuePair<string, string?>("PaySignal:Provider", defaultProvider));
        return host.CreateScope().ServiceProvider.GetRequiredService<IPaySignal>();
    }

    [Fact]
    public async Task a_call_with_no_provider_goes_to_the_only_one_registered()
    {
        var paddle = new FakePaymentProvider("paddle");

        var session = await ServiceFor(null, paddle).CreateCheckoutAsync(Checkout);

        session.TransactionId.Should().Be("txn-from-paddle");
        paddle.CheckoutRequests.Should().ContainSingle().Which.Should().Be(Checkout);
    }

    [Fact]
    public async Task a_call_naming_a_provider_goes_to_that_provider()
    {
        var paddle = new FakePaymentProvider("paddle");
        var stripe = new FakePaymentProvider("stripe");

        await ServiceFor("paddle", paddle, stripe).CreatePortalSessionAsync(new PortalRequest("ctm_1"), "stripe");

        stripe.PortalRequests.Should().ContainSingle();
        paddle.PortalRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task reading_a_purchase_goes_to_the_default_provider()
    {
        var paddle = new FakePaymentProvider("paddle");
        var stripe = new FakePaymentProvider("stripe");

        await ServiceFor("stripe", paddle, stripe).GetPurchaseAsync("txn_1");

        stripe.PurchaseLookups.Should().Equal("txn_1");
        paddle.PurchaseLookups.Should().BeEmpty();
    }

    [Fact]
    public async Task cancelling_goes_to_the_named_provider()
    {
        var paddle = new FakePaymentProvider("paddle");

        await ServiceFor(null, paddle).CancelSubscriptionAsync("sub_1", "paddle");

        paddle.Cancellations.Should().Equal("sub_1");
    }

    [Fact]
    public async Task a_call_with_several_providers_and_no_default_fails_rather_than_guessing()
    {
        var service = ServiceFor(null, new FakePaymentProvider("paddle"), new FakePaymentProvider("stripe"));

        var create = () => service.CreateCheckoutAsync(Checkout);

        await create.Should().ThrowAsync<PaySignalException>();
    }

    [Fact]
    public async Task a_blank_transaction_id_is_refused_before_any_provider_is_called()
    {
        var paddle = new FakePaymentProvider("paddle");

        var read = () => ServiceFor(null, paddle).GetPurchaseAsync(" ");

        await read.Should().ThrowAsync<ArgumentException>();
        paddle.PurchaseLookups.Should().BeEmpty();
    }
}
