using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

public class ProviderResolverTests
{
    private static ProviderResolver ResolverFor(string? defaultProvider, params FakePaymentProvider[] providers)
    {
        var host = TestHost.Build(
            builder => builder.WithProviders(providers),
            settings: new KeyValuePair<string, string?>("PaySignal:Provider", defaultProvider));
        return host.CreateScope().ServiceProvider.GetRequiredService<ProviderResolver>();
    }

    [Fact]
    public void resolve_uses_the_only_registered_provider()
    {
        var only = new FakePaymentProvider("paddle");

        ResolverFor(null, only).Resolve(null).Should().BeSameAs(only);
    }

    [Fact]
    public void resolve_uses_the_configured_default_when_several_are_registered()
    {
        var paddle = new FakePaymentProvider("paddle");
        var stripe = new FakePaymentProvider("stripe");

        ResolverFor("stripe", paddle, stripe).Resolve(null).Should().BeSameAs(stripe);
    }

    [Fact]
    public void resolve_prefers_the_name_in_the_call_over_the_default()
    {
        var paddle = new FakePaymentProvider("paddle");
        var stripe = new FakePaymentProvider("stripe");

        ResolverFor("stripe", paddle, stripe).Resolve("paddle").Should().BeSameAs(paddle);
    }

    [Fact]
    public void resolve_throws_when_several_are_registered_and_none_is_named()
    {
        var resolver = ResolverFor(null, new FakePaymentProvider("paddle"), new FakePaymentProvider("stripe"));

        var resolve = () => resolver.Resolve(null);

        resolve.Should().Throw<PaySignalException>().WithMessage("*Several payment providers*");
    }

    [Fact]
    public void resolve_throws_when_none_is_registered()
    {
        var resolve = () => ResolverFor(null).Resolve(null);

        resolve.Should().Throw<PaySignalException>().WithMessage("*No payment provider is registered*");
    }

    [Fact]
    public void resolve_throws_when_the_named_provider_is_not_registered()
    {
        var resolver = ResolverFor(null, new FakePaymentProvider("paddle"));

        var resolve = () => resolver.Resolve("stripe");

        resolve.Should().Throw<PaySignalException>().WithMessage("*'stripe'*");
    }

    [Fact]
    public void find_matches_the_name_without_regard_to_case()
    {
        var paddle = new FakePaymentProvider("paddle");

        ResolverFor(null, paddle).Find("PADDLE").Should().BeSameAs(paddle);
    }

    [Fact]
    public void find_returns_null_for_a_provider_that_is_not_registered()
    {
        ResolverFor(null, new FakePaymentProvider("paddle")).Find("stripe").Should().BeNull();
    }
}
