namespace PaySignal;

/// <summary>
/// The buyer's bank took a payment back. Raised unless the provider says the chargeback is for
/// part of the charge only. What a chargeback means for the app is the app's to decide; most
/// treat it exactly as <see cref="Refunded"/>.
/// </summary>
public sealed record ChargedBack(
    string Provider,
    PaymentRefs Refs,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null)
    : PaymentSignal(Provider, Refs, EventId, OccurredAt);
