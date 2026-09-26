using FluentAssertions;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PaySignal.Paddle;

namespace PaySignal.Tests.Paddle.TestSupport;

/// <summary>Builds providers and signed webhook requests for the tests.</summary>
internal static class PaddleTestHost
{
    public const string WebhookSecret = "whsec_test";

    public static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    public static PaddleProvider Provider(FakePaddleHttp http, Action<PaddleOptions>? configure = null)
    {
        var options = new PaddleOptions { ApiKey = "key", WebhookSecret = WebhookSecret };
        configure?.Invoke(options);
        return new PaddleProvider(http, Options.Create(options));
    }

    public static PaddleProvider WebhookProvider(Action<PaddleOptions>? configure = null) =>
        Provider(new FakePaddleHttp(HttpStatusCode.OK, "{}"), configure);

    public static WebhookRequest Signed(string body, DateTimeOffset? signedAt = null, string secret = WebhookSecret) =>
        new(body, [new("Paddle-Signature", SignatureHeader(body, signedAt ?? Now, secret))]);

    public static string SignatureHeader(string body, DateTimeOffset signedAt, string secret)
    {
        var ts = signedAt.ToUnixTimeSeconds();
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{ts}:{body}"));
        return $"ts={ts};h1={Convert.ToHexStringLower(hash)}";
    }

    /// <summary>Delivers a correctly signed webhook and returns the signal it maps to, or null for none.</summary>
    public static async Task<PaymentSignal?> SignalFor(string body)
    {
        var outcome = await WebhookProvider().ReadWebhookAsync(Signed(body), Now);

        outcome.IsRejected.Should().BeFalse("the webhook was signed with the configured secret");
        return outcome.Signal;
    }
}
