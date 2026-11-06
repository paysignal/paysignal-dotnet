using FluentAssertions;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using PaySignal.Paddle;

namespace PaySignal.Tests.Paddle.TestSupport;

/// <summary>Builds providers and signed webhook requests for the tests.</summary>
internal static class PaddleTestHost
{
    public const string WebhookSecret = "whsec_test";

    public const string CheckoutSigningKey = "checkout_signing_key_test";

    public static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    public static PaddleProvider Provider(IHttpClientFactory http, Action<PaddleOptions>? configure = null)
    {
        var options = new PaddleOptions { ApiKey = "key", WebhookSecret = WebhookSecret, CheckoutSigningKey = CheckoutSigningKey };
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

    /// <summary>
    /// A transaction payload, a webhook's or an API reply's, with its <c>custom_data</c> signed as
    /// <c>CreateCheckoutAsync</c> signs a checkout: for <paramref name="priceId"/>, or the first price it bought.
    /// </summary>
    public static string WithCheckoutSignature(string body, string? priceId = null, string key = CheckoutSigningKey)
    {
        var root = JsonNode.Parse(body)!.AsObject();
        var transaction = root["data"]!.AsObject();
        var customData = transaction["custom_data"]!.AsObject();

        var appData = customData
            .Where(pair => pair.Key is not ("subject" or "plan" or "signature") && pair.Value?.GetValueKind() == JsonValueKind.String)
            .ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>());

        customData["signature"] = CheckoutSignature.Sign(
            key,
            priceId ?? transaction["items"]![0]!["price"]!["id"]!.GetValue<string>(),
            customData["subject"]!.GetValue<string>(),
            customData["plan"]!.GetValue<string>(),
            appData);
        return root.ToJsonString();
    }

    /// <summary>Delivers a correctly signed webhook and returns the signal it maps to, or null for none.</summary>
    public static async Task<PaymentSignal?> SignalFor(string body) => (await OutcomeFor(body)).Signal;

    /// <summary>Delivers a correctly signed webhook and returns what the provider made of it.</summary>
    public static async Task<WebhookOutcome> OutcomeFor(string body, Action<PaddleOptions>? configure = null)
    {
        var outcome = await WebhookProvider(configure).ReadWebhookAsync(Signed(body), Now);

        outcome.IsRejected.Should().BeFalse("the webhook was signed with the configured secret");
        return outcome;
    }
}
