using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using PaySignal.Paddle;

namespace PaySignal.Tests.Paddle;

public class PaddleSignatureTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(5);

    private static string ComputeSignatureHeader(string ts, string body, string secret)
    {
        var payload = $"{ts}:{body}";
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload));
        var h1 = Convert.ToHexString(hash).ToLower();
        return $"ts={ts};h1={h1}";
    }

    [Fact]
    public void Verify_returns_true_for_valid_signature_within_tolerance()
    {
        var body = "{\"event_type\":\"transaction.completed\"}";
        var secret = "my-webhook-secret";
        var header = ComputeSignatureHeader("1234567890", body, secret);

        PaddleSignature.Verify(header, body, secret, Now, Tolerance).Should().BeTrue();
    }

    [Fact]
    public void Verify_is_case_insensitive_for_hex_digest()
    {
        var body = "{}";
        var secret = "secret";
        var ts = "1234567890";
        var payload = $"{ts}:{body}";
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload));
        var h1Upper = Convert.ToHexString(hash).ToUpper();
        var header = $"ts={ts};h1={h1Upper}";

        PaddleSignature.Verify(header, body, secret, Now, Tolerance).Should().BeTrue();
    }

    [Fact]
    public void Verify_returns_false_when_timestamp_is_stale()
    {
        var body = "{}";
        var secret = "secret";
        var header = ComputeSignatureHeader("1234567890", body, secret);

        var later = Now.AddSeconds(6);

        PaddleSignature.Verify(header, body, secret, later, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_when_timestamp_is_in_the_future_beyond_tolerance()
    {
        var body = "{}";
        var secret = "secret";
        var header = ComputeSignatureHeader("1234567896", body, secret);

        PaddleSignature.Verify(header, body, secret, Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_for_non_numeric_timestamp()
    {
        var body = "{}";
        var secret = "secret";
        var header = ComputeSignatureHeader("notanumber", body, secret);

        PaddleSignature.Verify(header, body, secret, Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_for_wrong_secret()
    {
        var body = "{}";
        var header = ComputeSignatureHeader("1234567890", body, "correct-secret");

        PaddleSignature.Verify(header, body, "wrong-secret", Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_for_tampered_body()
    {
        var originalBody = "{\"event_type\":\"transaction.completed\"}";
        var tamperedBody = "{\"event_type\":\"subscription.canceled\"}";
        var secret = "my-secret";
        var header = ComputeSignatureHeader("1234567890", originalBody, secret);

        PaddleSignature.Verify(header, tamperedBody, secret, Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_for_empty_header()
    {
        PaddleSignature.Verify("", "{}", "secret", Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_for_empty_secret()
    {
        var header = ComputeSignatureHeader("1234567890", "{}", "secret");
        PaddleSignature.Verify(header, "{}", "", Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_when_ts_part_is_missing()
    {
        var body = "{}";
        var secret = "secret";
        var payload = $"1234567890:{body}";
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload));
        var h1 = Convert.ToHexString(hash).ToLower();
        // Only h1, no ts=
        var header = $"h1={h1}";

        PaddleSignature.Verify(header, body, secret, Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_when_h1_part_is_missing()
    {
        // Only ts, no h1=
        PaddleSignature.Verify("ts=1234567890", "{}", "secret", Now, Tolerance).Should().BeFalse();
    }

    [Fact]
    public void Verify_returns_false_when_h1_is_not_valid_hex()
    {
        PaddleSignature.Verify("ts=1234567890;h1=nothex!", "{}", "secret", Now, Tolerance).Should().BeFalse();
    }

    // What a rejected webhook is reported as: the cause that points at the fix.

    [Fact]
    public void Check_reports_a_missing_secret_before_anything_else()
    {
        PaddleSignature.Check("", "{}", "", Now, Tolerance).Should().Be(SignatureCheck.SecretNotConfigured);
    }

    [Fact]
    public void Check_reports_an_unsigned_request()
    {
        PaddleSignature.Check("", "{}", "secret", Now, Tolerance).Should().Be(SignatureCheck.NoSignature);
    }

    [Fact]
    public void Check_reports_a_header_with_no_readable_timestamp_as_malformed()
    {
        PaddleSignature.Check("h1=abcd", "{}", "secret", Now, Tolerance).Should().Be(SignatureCheck.Malformed);
    }

    [Fact]
    public void Check_reports_a_timestamp_outside_the_tolerance_as_stale_even_when_the_hmac_is_wrong()
    {
        // Stale is the cause worth acting on first: fix the clock or the cold start, then the secret.
        PaddleSignature.Check("ts=1234567800;h1=abcd", "{}", "secret", Now, Tolerance).Should().Be(SignatureCheck.Stale);
    }

    [Theory]
    [InlineData(long.MinValue)]
    [InlineData(-9223372035620207918)] // long.MinValue + Now: the gap to Now is exactly long.MinValue
    [InlineData(long.MaxValue)]
    public void Check_reports_an_extreme_timestamp_as_stale_rather_than_failing(long ts)
    {
        PaddleSignature.Check($"ts={ts};h1=00", "{}", "secret", Now, Tolerance).Should().Be(SignatureCheck.Stale);
    }

    [Fact]
    public void Check_reports_a_wrong_secret_as_a_mismatch()
    {
        var header = ComputeSignatureHeader("1234567890", "{}", "correct-secret");

        PaddleSignature.Check(header, "{}", "wrong-secret", Now, Tolerance).Should().Be(SignatureCheck.Mismatch);
    }

    [Fact]
    public void Check_accepts_a_signature_a_second_inside_the_tolerance_however_late_in_that_second_it_arrives()
    {
        // Paddle signs whole seconds, so the tolerance is compared in whole seconds too.
        var header = ComputeSignatureHeader("1234567890", "{}", "secret");
        var justInside = Now.AddSeconds(5).AddMilliseconds(900);

        PaddleSignature.Check(header, "{}", "secret", justInside, Tolerance).Should().Be(SignatureCheck.Valid);
    }
}
