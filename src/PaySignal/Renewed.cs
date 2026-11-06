using System.Text.Json.Serialization;

namespace PaySignal;

/// <summary>
/// A recurring charge succeeded. The subscription is in <see cref="PaymentSignal.Refs"/>; the
/// app finds the purchase it belongs to.
/// </summary>
/// <param name="Provider">Which provider reported it.</param>
/// <param name="Refs">The provider's identifiers for the payment.</param>
/// <param name="PeriodEndsAt">When the period just paid for ends.</param>
/// <param name="EventId">The provider's id for the event, or null when read from a transaction directly.</param>
/// <param name="OccurredAt">When the provider says it happened, or null on the same terms as <paramref name="EventId"/>.</param>
public sealed record Renewed(
    string Provider,
    PaymentRefs Refs,
    [property: JsonPropertyName("periodEndsAt")] DateTimeOffset PeriodEndsAt,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
