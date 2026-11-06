using System.Text.Json.Serialization;

namespace PaySignal;

/// <summary>
/// Whether a subscription will renew, as it stands now. Raised on every update the provider
/// reports for the subscription, not only when the answer changes, so a handler sets state from
/// it and does not act on the transition — the library keeps no history to tell one from a repeat.
/// </summary>
/// <remarks>
/// Providers can deliver a subscription's updates out of order, and redeliver an old one days later. A
/// handler keeps the <see cref="PaymentSignal.OccurredAt"/> of the last one it applied for the
/// subscription, and skips one that is older.
/// </remarks>
/// <param name="Provider">Which provider reported it.</param>
/// <param name="Refs">The provider's identifiers for the payment.</param>
/// <param name="WillRenew">
/// True only while the subscription is active or in a trial, with nothing scheduled to stop it. False
/// when the customer has switched renewal off and the term is running out, while the subscription is
/// paused or a payment is overdue, and once it is cancelled. This signal never ends a subscription:
/// <see cref="Ended"/> does. A paused or overdue subscription raises no signal of its own.
/// </param>
/// <param name="EventId">The provider's id for the event, or null when read from a transaction directly.</param>
/// <param name="OccurredAt">When the provider says it happened, or null on the same terms as <paramref name="EventId"/>.</param>
public sealed record RenewalChanged(
    string Provider,
    PaymentRefs Refs,
    [property: JsonPropertyName("willRenew")] bool WillRenew,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
