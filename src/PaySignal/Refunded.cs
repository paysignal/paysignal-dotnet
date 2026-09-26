namespace PaySignal;

/// <summary>
/// A payment was refunded in full and the provider has approved it. A partial refund is a
/// correction to part of a charge and raises no signal.
/// </summary>
public sealed record Refunded(
    string Provider,
    PaymentRefs Refs,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
