using System.Text.Json.Serialization;

namespace PaySignal;

/// <summary>
/// A checkout the provider has set up, ready for the buyer to be sent to. It serialises to the spec's
/// <c>CheckoutSession</c>, <c>{ "transactionId": …, "checkoutUrl": … }</c>, the shape <c>&lt;paysignal-checkout&gt;</c>
/// reads, whatever naming policy the app's JSON has, so the app's checkout route can answer with it as it is.
/// </summary>
/// <param name="TransactionId">The provider's id for the transaction the buyer will pay.</param>
/// <param name="CheckoutUrl">
/// Where to send the buyer, if the provider supplied a URL. Null when it did not, which the app
/// reports rather than redirecting nowhere.
/// </param>
public sealed record CheckoutSession(
    [property: JsonPropertyName("transactionId")] string TransactionId,
    [property: JsonPropertyName("checkoutUrl")] string? CheckoutUrl);
