namespace PaySignal;

/// <summary>
/// A subscription is over. Providers report this when the term runs out, not when the customer
/// switches renewal off, which is <see cref="RenewalChanged"/>.
/// </summary>
public sealed record Ended(
    string Provider,
    PaymentRefs Refs,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
