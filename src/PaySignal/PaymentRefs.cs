using System.Text.Json.Serialization;

namespace PaySignal;

/// <summary>
/// The provider's own identifiers for a payment. Any of them may be absent: a one-time purchase
/// has no subscription, and only a refund or chargeback has an adjustment.
/// </summary>
/// <remarks>
/// These are the only handle an app has on a payment after the first signal, so the app saves
/// the ones it needs when it handles <see cref="Purchased"/>, next to the provider's name.
/// </remarks>
/// <param name="TransactionId">The payment itself.</param>
/// <param name="SubscriptionId">The subscription the payment belongs to, if it recurs.</param>
/// <param name="CustomerId">The provider's record of the buyer. What its customer portal is opened for.</param>
/// <param name="AdjustmentId">The refund, chargeback or reversal, on the signals that report one.</param>
public sealed record PaymentRefs(
    [property: JsonPropertyName("transactionId")] string? TransactionId = null,
    [property: JsonPropertyName("subscriptionId")] string? SubscriptionId = null,
    [property: JsonPropertyName("customerId")] string? CustomerId = null,
    [property: JsonPropertyName("adjustmentId")] string? AdjustmentId = null);
