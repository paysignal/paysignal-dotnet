using System.Text.Json.Serialization;

namespace PaySignal;

/// <summary>
/// Something that happened to a payment, in terms that do not depend on which provider reported
/// it. An app subscribes to the kinds it cares about with <see cref="IPaymentHandler{TSignal}"/>.
/// </summary>
/// <param name="Provider">Which provider reported it, as named by <see cref="IPaymentProvider.Name"/>.</param>
/// <param name="Refs">The provider's identifiers for the payment.</param>
/// <param name="EventId">
/// The provider's id for the event that produced the signal. Null when the signal came from
/// reading a transaction directly rather than from a webhook.
/// </param>
/// <param name="OccurredAt">When the provider says it happened. Null on the same terms as <paramref name="EventId"/>.</param>
/// <remarks>
/// Serialised with <see cref="System.Text.Json.JsonSerializer"/> as a <see cref="PaymentSignal"/>, a signal is
/// the spec's <c>Signal</c> JSON: a <c>signal</c> property naming its kind, written first, then its fields under
/// the spec's names, whatever naming policy the serialiser has, and <c>appData</c>'s keys as the app sent them.
/// <c>JsonSerializer.Deserialize&lt;PaymentSignal&gt;</c> reads it back as the right signal, so an
/// <see cref="ISignalDispatcher"/> that queues signals can carry them as JSON, and a worker in another language reads
/// the same JSON. Reading one back needs <c>signal</c> first, where it is written, unless the reader's options set
/// <c>AllowOutOfOrderMetadataProperties</c> (.NET 9 and later). Serialised as its own type, such as
/// <see cref="Purchased"/>, a signal has no <c>signal</c> property and can't be read back that way.
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "signal")]
[JsonDerivedType(typeof(Purchased), nameof(Purchased))]
[JsonDerivedType(typeof(Renewed), nameof(Renewed))]
[JsonDerivedType(typeof(RenewalChanged), nameof(RenewalChanged))]
[JsonDerivedType(typeof(Ended), nameof(Ended))]
[JsonDerivedType(typeof(Refunded), nameof(Refunded))]
[JsonDerivedType(typeof(ChargedBack), nameof(ChargedBack))]
[JsonDerivedType(typeof(ChargebackReversed), nameof(ChargebackReversed))]
public abstract record PaymentSignal(
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("refs")] PaymentRefs Refs,
    [property: JsonPropertyName("eventId")] string? EventId = null,
    [property: JsonPropertyName("occurredAt")] DateTimeOffset? OccurredAt = null);
