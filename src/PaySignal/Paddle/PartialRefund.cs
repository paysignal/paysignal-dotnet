namespace PaySignal.Paddle;

/// <summary>
/// An approved refund Paddle doesn't mark <c>full</c>. Whether it gives back the whole payment depends on the
/// transaction's total and its other refunds, which the webhook doesn't carry, so the provider reads the
/// transaction before it raises <see cref="Signal"/>.
/// </summary>
/// <param name="TransactionId">The transaction refunded.</param>
/// <param name="AdjustmentId">This refund's adjustment.</param>
/// <param name="Total">What this refund gives back, tax included, in the currency's lowest unit.</param>
/// <param name="Signal">The signal to raise once the refunds on the transaction add up to what was paid.</param>
internal sealed record PartialRefund(string TransactionId, string AdjustmentId, long Total, Refunded Signal);
