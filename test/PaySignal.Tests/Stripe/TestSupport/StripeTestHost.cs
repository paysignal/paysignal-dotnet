using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using PaySignal.Stripe;

namespace PaySignal.Tests.Stripe.TestSupport;

/// <summary>Builds providers, signed webhook requests and signed sessions for the tests.</summary>
internal static class StripeTestHost
{
    public const string SecretKey = "sk_test_51testkey";

    public const string WebhookSecret = "whsec_test";

    public const string CheckoutSigningKey = "checkout_signing_key_test";

    public static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    public static StripeOptions Options(Action<StripeOptions>? configure = null)
    {
        var options = new StripeOptions { SecretKey = SecretKey, WebhookSecret = WebhookSecret, CheckoutSigningKey = CheckoutSigningKey };
        configure?.Invoke(options);
        return options;
    }

    public static StripeProvider Provider(IHttpClientFactory http, Action<StripeOptions>? configure = null) =>
        new(http, Microsoft.Extensions.Options.Options.Create(Options(configure)));

    public static WebhookRequest Signed(string body, DateTimeOffset? signedAt = null, string secret = WebhookSecret) =>
        new(body, [new("Stripe-Signature", SignatureHeader(body, signedAt ?? Now, secret))]);

    public static string SignatureHeader(string body, DateTimeOffset signedAt, string secret)
    {
        var t = signedAt.ToUnixTimeSeconds();
        return $"t={t},v1={Hmac(secret, $"{t}.{body}")}";
    }

    public static string Hmac(string secret, string text) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// A Checkout Session, as a webhook delivers it or as it is read, with its <c>metadata</c> signed as
    /// <c>CreateCheckoutAsync</c> signs a checkout: for <paramref name="priceId"/>, or the first price its line items
    /// name. The session is the body itself, or its <c>data.object</c> for an event.
    /// </summary>
    public static string WithCheckoutSignature(string body, string? priceId = null, string key = CheckoutSigningKey)
    {
        var root = JsonNode.Parse(body)!.AsObject();
        var session = root["object"]?.GetValue<string>() == "event" ? root["data"]!["object"]!.AsObject() : root;
        var metadata = session["metadata"]!.AsObject();

        var appData = metadata
            .Where(pair => pair.Key is not ("subject" or "item" or "signature") && pair.Value?.GetValueKind() == JsonValueKind.String)
            .ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>());

        metadata["signature"] = CheckoutSignature.Sign(
            key,
            priceId ?? session["line_items"]!["data"]![0]!["price"]!["id"]!.GetValue<string>(),
            metadata["subject"]!.GetValue<string>(),
            metadata["item"]!.GetValue<string>(),
            appData);
        return root.ToJsonString();
    }

    /// <summary>A body with changes made to its JSON, for a state the sandbox run didn't record.</summary>
    public static string Edited(string body, Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(body)!.AsObject();
        edit(root);
        return root.ToJsonString();
    }

    /// <summary>The event's <c>data.object</c>, for <see cref="Edited"/>.</summary>
    public static JsonObject ObjectOf(JsonObject root) => root["data"]!["object"]!.AsObject();

    /// <summary>Delivers a correctly signed webhook and returns what the provider made of it.</summary>
    public static async Task<WebhookOutcome> OutcomeFor(string body, StripeHttp? http = null, Action<StripeOptions>? configure = null)
    {
        var outcome = await Provider(http ?? new StripeHttp(), configure).ReadWebhookAsync(Signed(body), Now);

        outcome.IsRejected.Should().BeFalse("the webhook was signed with the configured secret");
        return outcome;
    }
}
