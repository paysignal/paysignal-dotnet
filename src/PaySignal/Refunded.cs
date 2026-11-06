namespace PaySignal;

/// <summary>
/// A payment was refunded in full and the provider has approved it: the approved refunds on it add up
/// to what the buyer paid, in one refund or several, however the provider marks them. A refund that
/// leaves part of the payment raises no signal.
/// </summary>
public sealed record Refunded(
    string Provider,
    PaymentRefs Refs,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
