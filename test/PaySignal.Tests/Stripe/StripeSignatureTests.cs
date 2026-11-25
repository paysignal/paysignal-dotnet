using FluentAssertions;
using PaySignal.Stripe;
using PaySignal.Tests.Stripe.TestSupport;

namespace PaySignal.Tests.Stripe;

public class StripeSignatureTests
{
    private const string Body = """{"id":"evt_1","type":"invoice.paid"}""";
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(300);
    private static readonly DateTimeOffset Now = StripeTestHost.Now;

    private static StripeSignatureCheck Check(string header, string secret = StripeTestHost.WebhookSecret, string body = Body) =>
        StripeSignature.Check(header, body, secret, Now, Tolerance);

    private static string V1(DateTimeOffset at, string secret = StripeTestHost.WebhookSecret, string body = Body) =>
        StripeTestHost.Hmac(secret, $"{at.ToUnixTimeSeconds()}.{body}");

    [Fact]
    public void a_signature_over_the_timestamp_and_the_body_is_valid() =>
        Check(StripeTestHost.SignatureHeader(Body, Now, StripeTestHost.WebhookSecret)).Should().Be(StripeSignatureCheck.Valid);

    [Fact]
    public void while_a_secret_is_rolled_any_v1_may_match()
    {
        var header = $"t={Now.ToUnixTimeSeconds()},v1={V1(Now, "whsec_old")},v1={V1(Now)}";

        Check(header).Should().Be(StripeSignatureCheck.Valid);
    }

    [Fact]
    public void a_v0_signature_is_ignored_even_when_it_would_match()
    {
        var header = $"t={Now.ToUnixTimeSeconds()},v0={V1(Now)}";

        Check(header).Should().Be(StripeSignatureCheck.Mismatch);
    }

    [Fact]
    public void spaces_after_the_commas_are_allowed() =>
        Check($"t={Now.ToUnixTimeSeconds()}, v1={V1(Now)}").Should().Be(StripeSignatureCheck.Valid);

    [Fact]
    public void no_secret_is_reported_before_anything_else() =>
        Check("garbage", secret: string.Empty).Should().Be(StripeSignatureCheck.SecretNotConfigured);

    [Fact]
    public void no_header_is_an_unsigned_request() =>
        Check(string.Empty).Should().Be(StripeSignatureCheck.NoSignature);

    [Theory]
    [InlineData("v1=abc")]
    [InlineData("t=soon,v1=abc")]
    public void a_header_without_a_readable_timestamp_is_malformed(string header) =>
        Check(header).Should().Be(StripeSignatureCheck.Malformed);

    [Fact]
    public void a_timestamp_outside_the_tolerance_is_stale_in_either_direction()
    {
        Check($"t={Now.AddSeconds(-301).ToUnixTimeSeconds()},v1={V1(Now.AddSeconds(-301))}").Should().Be(StripeSignatureCheck.Stale);
        Check($"t={Now.AddSeconds(301).ToUnixTimeSeconds()},v1={V1(Now.AddSeconds(301))}").Should().Be(StripeSignatureCheck.Stale);
        Check($"t={Now.AddSeconds(-300).ToUnixTimeSeconds()},v1={V1(Now.AddSeconds(-300))}").Should().Be(StripeSignatureCheck.Valid);
    }

    [Theory]
    [InlineData(long.MinValue)]
    [InlineData(-9223372035054775808)]
    [InlineData(long.MaxValue)]
    public void an_extreme_timestamp_is_stale_rather_than_an_error(long t) =>
        Check($"t={t},v1=00").Should().Be(StripeSignatureCheck.Stale);

    [Fact]
    public async Task an_unsigned_request_with_an_extreme_timestamp_is_rejected_not_failed()
    {
        var request = new WebhookRequest(Body, [new("Stripe-Signature", "t=-9223372035054775808,v1=00")]);

        var outcome = await StripeTestHost.Provider(new StripeHttp()).ReadWebhookAsync(request, Now);

        outcome.Rejection.Should().Be(WebhookRejection.Stale);
    }

    [Fact]
    public void another_secret_a_changed_body_or_a_signature_that_is_not_hex_is_a_mismatch()
    {
        Check(StripeTestHost.SignatureHeader(Body, Now, "whsec_other")).Should().Be(StripeSignatureCheck.Mismatch);
        Check(StripeTestHost.SignatureHeader(Body, Now, StripeTestHost.WebhookSecret), body: Body + " ").Should().Be(StripeSignatureCheck.Mismatch);
        Check($"t={Now.ToUnixTimeSeconds()},v1=not-hex").Should().Be(StripeSignatureCheck.Mismatch);
        Check($"t={Now.ToUnixTimeSeconds()}").Should().Be(StripeSignatureCheck.Mismatch);
    }

    [Theory]
    [InlineData("", WebhookRejection.SecretNotConfigured)]
    [InlineData("no-header", WebhookRejection.NoSignature)]
    [InlineData("malformed", WebhookRejection.Malformed)]
    [InlineData("stale", WebhookRejection.Stale)]
    [InlineData("mismatch", WebhookRejection.Mismatch)]
    public async Task the_provider_rejects_with_the_code_the_check_points_at(string scenario, WebhookRejection expected)
    {
        var provider = StripeTestHost.Provider(new StripeHttp(), options => options.WebhookSecret = scenario == string.Empty ? null : StripeTestHost.WebhookSecret);
        var header = scenario switch
        {
            "no-header" => null,
            "malformed" => "v1=abc",
            "stale" => StripeTestHost.SignatureHeader(Body, Now.AddMinutes(-10), StripeTestHost.WebhookSecret),
            "mismatch" => StripeTestHost.SignatureHeader(Body, Now, "whsec_other"),
            _ => StripeTestHost.SignatureHeader(Body, Now, StripeTestHost.WebhookSecret),
        };
        var request = new WebhookRequest(Body, header is null ? [] : [new("Stripe-Signature", header)]);

        var outcome = await provider.ReadWebhookAsync(request, Now);

        outcome.Rejection.Should().Be(expected);
        outcome.Detail.Should().NotContain(StripeTestHost.WebhookSecret);
    }
}
