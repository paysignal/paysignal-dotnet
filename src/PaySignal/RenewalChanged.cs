namespace PaySignal;

/// <summary>
/// Whether a subscription will renew, as it stands now. Raised on every update the provider
/// reports for the subscription, not only when the answer changes, so a handler sets state from
/// it and does not act on the transition — the library keeps no history to tell one from a repeat.
/// </summary>
/// <param name="Provider">Which provider reported it.</param>
/// <param name="Refs">The provider's identifiers for the payment.</param>
/// <param name="WillRenew">
/// False when the customer has switched renewal off and the term is running out. The
/// subscription itself has not ended; <see cref="Ended"/> follows at the end of the term.
/// </param>
/// <param name="EventId">The provider's id for the event, or null when read from a transaction directly.</param>
/// <param name="OccurredAt">When the provider says it happened, or null on the same terms as <paramref name="EventId"/>.</param>
public sealed record RenewalChanged(
    string Provider,
    PaymentRefs Refs,
    bool WillRenew,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
