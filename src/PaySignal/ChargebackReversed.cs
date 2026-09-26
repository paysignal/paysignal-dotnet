namespace PaySignal;

/// <summary>
/// A chargeback was won: the money came back, so whatever <see cref="ChargedBack"/> took away
/// can be restored.
/// </summary>
public sealed record ChargebackReversed(
    string Provider,
    PaymentRefs Refs,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
