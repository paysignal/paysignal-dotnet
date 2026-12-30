using System.Text.Json.Serialization;

namespace PaySignal;

/// <summary>
/// A first payment landed for a checkout the app started. The only signal that carries who the
/// purchase is for: later signals identify it by <see cref="PaymentSignal.Refs"/> alone, and the
/// app looks the rest up in its own records.
/// </summary>
/// <remarks>
/// Raised only for a checkout the app's server signed: the subject, the item and the app data are the
/// ones it sent, unchanged, and the payment bought the price it signed for.
/// </remarks>
/// <param name="Provider">Which provider reported it.</param>
/// <param name="Refs">The provider's identifiers for the payment.</param>
/// <param name="Subject">The app's own id for the buyer, as passed to <see cref="CheckoutRequest"/>.</param>
/// <param name="Item">The app's own id for what was bought.</param>
/// <param name="AppData">Every other key/value the app sent with the checkout, returned untouched.</param>
/// <param name="TermEndsAt">
/// When the term just paid for ends, as the provider states it. Null for a one-off purchase.
/// </param>
/// <param name="EventId">The provider's id for the event, or null when read from a transaction directly.</param>
/// <param name="OccurredAt">When the provider says it happened, or null on the same terms as <paramref name="EventId"/>.</param>
public sealed record Purchased(
    string Provider,
    PaymentRefs Refs,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("item")] string Item,
    [property: JsonPropertyName("appData"), JsonConverter(typeof(VerbatimKeysJsonConverter))]
    IReadOnlyDictionary<string, string> AppData,
    [property: JsonPropertyName("termEndsAt")] DateTimeOffset? TermEndsAt = null,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt)
{
    /// <summary>
    /// The provider's ids for every price the payment bought, the one the checkout was signed for among
    /// them, so an app can check the item against what was paid for.
    /// </summary>
    [JsonPropertyName("priceIds")]
    public IReadOnlyList<string> PriceIds { get; init; } = [];

    /// <summary>
    /// The provider's id for the discount the payment had, or null when it had none: the one the app passed to the
    /// checkout (<see cref="CheckoutRequest.DiscountId"/>), or one the buyer entered there. An app that sells the
    /// same price again at the same terms, as a renewal at the price paid, passes it to that checkout.
    /// </summary>
    [JsonPropertyName("discountId")]
    public string? DiscountId { get; init; }
}
