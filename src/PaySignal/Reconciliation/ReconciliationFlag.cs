namespace PaySignal.Reconciliation;

/// <summary>One mismatch a reconciliation check found, newest first in <see cref="ReconciliationReport.Flags"/>.</summary>
/// <param name="Kind">What kind of mismatch it is.</param>
/// <param name="At">When it happened: the provider's <c>occurred_at</c> or <c>delivered_at</c> for a provider-side flag, this app's <c>ReceivedAt</c> for a log-side one.</param>
/// <param name="EventId">The provider's id for the event, when known.</param>
/// <param name="EventType">The provider's name for the event, when known.</param>
/// <param name="Detail">Words for a person: what was found, and what it usually means.</param>
public sealed record ReconciliationFlag(
    ReconciliationFlagKind Kind,
    DateTimeOffset At,
    string? EventId,
    string? EventType,
    string Detail);
