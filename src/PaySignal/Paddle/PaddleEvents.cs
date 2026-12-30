using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace PaySignal.Paddle;

/// <summary>
/// Turns Paddle's webhook payloads into signals. Everything that knows Paddle's event names and
/// field names lives here, so nothing above this file sees a Paddle string.
/// </summary>
internal static class PaddleEvents
{
    public const string ProviderName = "paddle";

    // The keys the library stamps into custom_data itself. Everything else in there is the app's.
    public const string SubjectKey = "subject";
    public const string ItemKey = "item";
    public const string SignatureKey = "signature";

    /// <summary>The <c>custom_data</c> keys PaySignal stamps itself, which the app's own data may not use.</summary>
    public static readonly IReadOnlyList<string> ReservedKeys = [SubjectKey, ItemKey, SignatureKey];

    // The origins of a transaction a checkout makes: one opened from Paddle.js, or one the app created through
    // the API. Paddle copies a subscription's custom_data onto the transactions it makes for that subscription
    // itself (a card change, a proration, a one-off charge), so only these two are ever a new purchase.
    private static readonly string[] CheckoutOrigins = ["web", "api"];

    /// <summary>
    /// The events <see cref="Read"/> turns into signals: the ones a notification destination must be
    /// subscribed to, since Paddle never sends an event a destination is not subscribed to.
    /// </summary>
    public static readonly IReadOnlyList<string> MappedEvents =
    [
        "transaction.completed",
        "subscription.updated",
        "subscription.canceled",
        "adjustment.created",
        "adjustment.updated",
    ];

    /// <summary>
    /// The signal for a webhook body, or null when the event is not one the app hears about, or
    /// lacks the fields it needs to be acted on.
    /// </summary>
    /// <param name="root">The parsed body.</param>
    /// <param name="checkoutSigningKey">The key the app's checkouts are signed with, which a purchase must verify against.</param>
    public static PaymentSignal? Read(JsonElement root, string? checkoutSigningKey)
    {
        if (root.ObjectOf("data") is not { } data)
            return null;

        var eventId = root.TextOf("event_id");
        var occurredAt = root.TimeOf("occurred_at");

        return root.TextOf("event_type") switch
        {
            "transaction.completed" => ReadTransaction(data, checkoutSigningKey, eventId, occurredAt),

            // Where a customer switching off renewal actually shows up. subscription.canceled does
            // not arrive until the term ends, up to a year later, so without this an app keeps
            // telling a cancelled customer their subscription renews.
            "subscription.updated" => ReadSubscriptionUpdated(data, eventId, occurredAt),
            "subscription.canceled" => ReadSubscriptionCanceled(data, eventId, occurredAt),

            // Refunds become final on adjustment.updated, when Paddle approves them; chargebacks
            // and their reversals arrive already approved on adjustment.created. The status gate
            // in ReadAdjustment means both events route to the same code.
            "adjustment.created" or "adjustment.updated" => ReadAdjustment(data, eventId, occurredAt),

            _ => null,
        };
    }

    /// <summary>
    /// Words for the log when <see cref="Read"/> returned null: which event it was, and the usual
    /// reason such an event raises nothing. Event names, ids and Paddle's own status words only,
    /// never anything of the buyer's.
    /// </summary>
    /// <param name="root">The parsed body.</param>
    /// <param name="checkoutSigningKey">The key <see cref="Read"/> was given.</param>
    public static string WhyIgnored(JsonElement root, string? checkoutSigningKey)
    {
        var eventType = root.TextOf("event_type");
        var label = LabelOf(root);

        if (root.ObjectOf("data") is not { } data)
            return $"{label}: it has no data object.";

        var reason = eventType switch
        {
            "transaction.completed" when data.TextOf("origin") == "subscription_recurring" =>
                "a renewal that names no subscription_id or no billing_period.ends_at.",
            "transaction.completed" when !TryReadPurchase(data, checkoutSigningKey, null, null, out _, out var whyNot) => whyNot,
            "transaction.completed" => "it is a purchase, so nothing kept it from raising Purchased.",
            "subscription.updated" or "subscription.canceled" =>
                "it names no subscription id.",
            "adjustment.created" or "adjustment.updated" =>
                "it is not an approved refund, chargeback or chargeback reversal, or it lacks an id or a total "
                + $"(status {data.TextOf("status") ?? "none"}, action {data.TextOf("action") ?? "none"}, type {data.TextOf("type") ?? "none"}).",
            _ => "it is not an event PaySignal maps.",
        };

        return $"{label}: {reason}";
    }

    /// <summary>
    /// An approved refund Paddle doesn't mark <c>full</c>, which <see cref="Read"/> leaves alone, since only a
    /// read of its transaction tells whether it gives back the whole payment. Null for any other body.
    /// </summary>
    /// <remarks>
    /// Paddle's dashboard takes an amount for a refund, and marks the refund <c>partial</c> even when the amount is
    /// the whole transaction; a payment can also be given back in several refunds. The webhook carries neither the
    /// transaction's total nor its other refunds. A refund naming no type is taken as <c>partial</c>, Paddle's default.
    /// </remarks>
    /// <param name="root">The parsed body.</param>
    public static PartialRefund? PartialRefundOf(JsonElement root)
    {
        if (root.TextOf("event_type") is not ("adjustment.created" or "adjustment.updated")
            || root.ObjectOf("data") is not { } data
            || data.TextOf("action") != "refund"
            || data.TextOf("type") == "full"
            || ApprovedAdjustmentRefs(data) is not { TransactionId: { } transactionId, AdjustmentId: { } adjustmentId } refs
            || data.ObjectOf("totals")?.AmountOf("total") is not { } total)
            return null;

        var signal = new Refunded(ProviderName, refs, root.TextOf("event_id"), root.TimeOf("occurred_at"));
        return new PartialRefund(transactionId, adjustmentId, total, signal);
    }

    /// <summary>
    /// Whether the approved refunds on a transaction, <paramref name="refund"/> among them, add up to what the
    /// buyer paid: its <c>details.totals.grand_total</c>, tax included and credits taken off. Null when the
    /// transaction names no grand total.
    /// </summary>
    /// <remarks>
    /// <paramref name="refund"/> counts once, and as approved, whatever the read says of it: the read can come
    /// before Paddle lists the refund on the transaction, or before it shows it approved.
    /// </remarks>
    /// <param name="transaction">The transaction, read with <c>include=adjustments</c>.</param>
    /// <param name="refund">The refund its webhook delivered.</param>
    public static bool? RefundsAddUp(JsonElement transaction, PartialRefund refund)
    {
        if (transaction.ObjectOf("details")?.ObjectOf("totals")?.AmountOf("grand_total") is not { } paid)
            return null;

        // A refund listed with no total counts for nothing, so it can keep access in place but never end it.
        var refundedBefore = transaction.ArrayOf("adjustments")
            .Where(adjustment => adjustment.TextOf("action") == "refund"
                && adjustment.TextOf("status") == "approved"
                && adjustment.TextOf("id") != refund.AdjustmentId)
            .Sum(adjustment => adjustment.ObjectOf("totals")?.AmountOf("total") ?? 0);

        return refundedBefore + refund.Total >= paid;
    }

    /// <summary>
    /// Words for the log when an approved refund leaves part of its transaction paid. Ids only, never an amount.
    /// </summary>
    /// <param name="root">The parsed body.</param>
    /// <param name="refund">The refund it delivered.</param>
    public static string WhyPartOfPayment(JsonElement root, PartialRefund refund) =>
        $"{LabelOf(root)}: refund {refund.AdjustmentId} gives back part of transaction {refund.TransactionId}, "
        + "and the approved refunds on it don't add up to what was paid.";

    /// <summary>
    /// Words for the log when Paddle has no transaction by the id a refund names, as for the demo ids of an event
    /// its simulator sent.
    /// </summary>
    /// <param name="root">The parsed body.</param>
    /// <param name="refund">The refund it delivered.</param>
    public static string WhyTransactionNotFound(JsonElement root, PartialRefund refund) =>
        $"{LabelOf(root)}: Paddle has no transaction {refund.TransactionId} to read, as for a simulated event's demo ids, "
        + $"so whether refund {refund.AdjustmentId} gives back all of it can't be told. Sending it again would change nothing.";

    /// <summary>
    /// Reads a transaction as a purchase, whether it arrived by webhook or was fetched by id.
    /// The two paths race by design — whichever gets there first wins and the other dedupes — so
    /// they must read a payload identically, or a renewal would reactivate or duplicate depending
    /// on which won. One reader means they cannot disagree.
    /// </summary>
    /// <remarks>
    /// <c>custom_data</c> is set by whoever opens the checkout, and Paddle.js opens one for any price with
    /// any data, so it is taken only with the signature <c>CreateCheckoutAsync</c> stamped on it. That
    /// signature covers the subject, the item, the app data and the price, so a value changed or added in
    /// the browser, or a payment for another price, fails it.
    /// </remarks>
    /// <param name="transaction">The transaction payload.</param>
    /// <param name="checkoutSigningKey">The key the app's checkouts are signed with.</param>
    /// <param name="eventId">The event that delivered it, or null when it was read by id.</param>
    /// <param name="occurredAt">When that event happened, or null on the same terms.</param>
    /// <param name="purchase">The purchase, when it is one.</param>
    /// <param name="whyNot">
    /// When it is not, why, in words for the log: Paddle's own words and the setting's name only, never
    /// anything from <c>custom_data</c>.
    /// </param>
    /// <returns>True when the transaction is a purchase from one of the app's own checkouts.</returns>
    public static bool TryReadPurchase(
        JsonElement transaction,
        string? checkoutSigningKey,
        string? eventId,
        DateTimeOffset? occurredAt,
        [NotNullWhen(true)] out Purchased? purchase,
        [NotNullWhen(false)] out string? whyNot)
    {
        purchase = null;

        // First, since a subscription's own transactions carry its custom_data, signature and all.
        var origin = transaction.TextOf("origin");
        if (origin is null || !CheckoutOrigins.Contains(origin, StringComparer.Ordinal))
        {
            whyNot = $"its origin is {origin ?? "missing"}, not a checkout (web or api), so it is not a new purchase.";
            return false;
        }

        var customData = transaction.ObjectOf("custom_data");
        var subject = customData?.TextOf(SubjectKey);
        var item = customData?.TextOf(ItemKey);
        if (customData is not { } stamped || subject is null || item is null)
        {
            whyNot = $"its custom_data does not carry both {SubjectKey} and {ItemKey}, so it did not come from a PaySignal checkout.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(checkoutSigningKey))
        {
            whyNot = "CheckoutSigningKey is not set, so the purchase cannot be verified.";
            return false;
        }

        if (stamped.TextOf(SignatureKey) is not { } signature)
        {
            whyNot = $"its custom_data carries no {SignatureKey}, so it did not come from a checkout this app signed: "
                + "it was opened in the browser, or made before checkouts were signed.";
            return false;
        }

        var appData = AppDataOf(stamped);
        var priceIds = PriceIdsOf(transaction);
        if (!priceIds.Any(priceId => CheckoutSignature.Verifies(signature, checkoutSigningKey, priceId, subject, item, appData)))
        {
            whyNot = $"its {SignatureKey} does not verify with this app's CheckoutSigningKey against its custom_data and the prices "
                + "it bought: the custom_data was changed after checkout, it paid for another price, or it was signed with another key.";
            return false;
        }

        purchase = new Purchased(
            ProviderName,
            RefsOf(transaction),
            subject,
            item,
            appData,
            // Paddle's own term end for the period just purchased: authoritative, and better than
            // any length an app computes. Absent on a one-off transaction.
            TermEndsAt: transaction.ObjectOf("billing_period")?.TimeOf("ends_at"),
            EventId: eventId,
            OccurredAt: occurredAt)
        {
            PriceIds = priceIds,
            DiscountId = transaction.TextOf("discount_id"),
        };
        whyNot = null;
        return true;
    }

    /// <summary>
    /// Whether Paddle has taken payment for a transaction and made what it bought, so that a purchase read
    /// from it is the one its webhook raises.
    /// </summary>
    /// <remarks>
    /// A transaction is <c>paid</c> once Paddle has taken payment, and <c>completed</c> about a second later,
    /// when the buyer can already be back on the app's return page. A checkout of a recurring price gets its
    /// <c>subscription_id</c> and <c>billing_period</c> in between, so until then it does not count: a purchase
    /// read from it would lack both, and an app that saved it could never match the subscription's later signals.
    /// </remarks>
    /// <param name="transaction">The transaction payload.</param>
    public static bool IsPaidFor(JsonElement transaction) => transaction.TextOf("status") switch
    {
        "completed" => true,
        "paid" => !BuysRecurringPrice(transaction)
            || (transaction.TextOf("subscription_id") is not null && transaction.ObjectOf("billing_period") is not null),
        _ => false,
    };

    private static PaymentSignal? ReadTransaction(
        JsonElement data, string? checkoutSigningKey, string? eventId, DateTimeOffset? occurredAt)
    {
        if (data.TextOf("origin") == "subscription_recurring")
            return ReadRenewal(data, eventId, occurredAt);

        return TryReadPurchase(data, checkoutSigningKey, eventId, occurredAt, out var purchase, out _) ? purchase : null;
    }

    // The app's own keys: every text value but the ones PaySignal stamps. A value that is not text never
    // came from CreateCheckoutAsync, which takes text only, so it is neither app data nor signed.
    private static Dictionary<string, string> AppDataOf(JsonElement customData)
    {
        var appData = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in customData.EnumerateObject())
        {
            if (ReservedKeys.Contains(property.Name, StringComparer.Ordinal) || property.Value.ValueKind != JsonValueKind.String)
                continue;

            appData[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        return appData;
    }

    // Each price the transaction bought, once, in Paddle's order.
    private static IReadOnlyList<string> PriceIdsOf(JsonElement transaction) =>
        ItemsOf(transaction)
            .Select(item => item.ObjectOf("price")?.TextOf("id"))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

    // A price that bills on a cycle is one Paddle makes a subscription for.
    private static bool BuysRecurringPrice(JsonElement transaction) =>
        ItemsOf(transaction).Any(item => item.ObjectOf("price")?.ObjectOf("billing_cycle") is not null);

    private static IEnumerable<JsonElement> ItemsOf(JsonElement transaction) => transaction.ArrayOf("items");

    /// <summary>
    /// A renewal charge. The payload is a transaction, not a subscription, and the two shapes
    /// differ where it matters: <c>id</c> is the transaction and the subscription is
    /// <c>subscription_id</c>, and the period end is <c>billing_period.ends_at</c> — a
    /// subscription's <c>current_billing_period</c> is not present here.
    /// </summary>
    private static Renewed? ReadRenewal(JsonElement data, string? eventId, DateTimeOffset? occurredAt)
    {
        var refs = RefsOf(data);
        if (refs.SubscriptionId is null || data.ObjectOf("billing_period")?.TimeOf("ends_at") is not { } periodEndsAt)
            return null;

        return new Renewed(ProviderName, refs, periodEndsAt, eventId, occurredAt);
    }

    /// <summary>
    /// Whether the subscription is still set to renew, from the event's current <c>status</c> and
    /// <c>scheduled_change</c>. Reading the current value rather than a transition makes
    /// redelivery harmless, and lets a cancellation removed on Paddle's side correct itself.
    /// </summary>
    /// <remarks>
    /// Only an <c>active</c> or <c>trialing</c> subscription with no cancel or pause scheduled renews.
    /// A <c>canceled</c> one carries no scheduled change, and Paddle sends its update at the same instant
    /// as <c>subscription.canceled</c>, in either order. Read from the scheduled change alone, it would
    /// say "renews" just after <see cref="Ended"/>. A <c>paused</c> or <c>past_due</c> one won't renew
    /// as things stand either.
    /// </remarks>
    private static RenewalChanged? ReadSubscriptionUpdated(JsonElement data, string? eventId, DateTimeOffset? occurredAt)
    {
        if (data.TextOf("id") is not { } subscriptionId)
            return null;

        var renewingStatus = data.TextOf("status") is "active" or "trialing";
        var stopScheduled = data.ObjectOf("scheduled_change")?.TextOf("action") is "cancel" or "pause";

        return new RenewalChanged(
            ProviderName,
            new PaymentRefs(SubscriptionId: subscriptionId, CustomerId: data.TextOf("customer_id")),
            WillRenew: renewingStatus && !stopScheduled,
            eventId,
            occurredAt);
    }

    private static Ended? ReadSubscriptionCanceled(JsonElement data, string? eventId, DateTimeOffset? occurredAt)
    {
        if (data.TextOf("id") is not { } subscriptionId)
            return null;

        return new Ended(
            ProviderName,
            new PaymentRefs(SubscriptionId: subscriptionId, CustomerId: data.TextOf("customer_id")),
            eventId,
            occurredAt);
    }

    /// <summary>
    /// A refund, a chargeback, or the reversal of a chargeback. Only an approved adjustment
    /// counts: refunds are created <c>pending_approval</c> and Paddle can still reject one.
    /// </summary>
    /// <remarks>
    /// A refund Paddle marks full gives back the whole payment. One it doesn't is left to the provider
    /// (<see cref="PartialRefundOf"/>), which reads the transaction to see whether the refunds on it add up
    /// to what was paid. A chargeback disputes the charge as a whole, so only one explicitly marked partial
    /// is left alone, and one naming no type is taken as the full charge it almost always is.
    /// </remarks>
    private static PaymentSignal? ReadAdjustment(JsonElement data, string? eventId, DateTimeOffset? occurredAt)
    {
        if (ApprovedAdjustmentRefs(data) is not { } refs)
            return null;

        var type = data.TextOf("type");

        return data.TextOf("action") switch
        {
            "refund" when type == "full" => new Refunded(ProviderName, refs, eventId, occurredAt),
            "chargeback" when type != "partial" => new ChargedBack(ProviderName, refs, eventId, occurredAt),
            "chargeback_reverse" => new ChargebackReversed(ProviderName, refs, eventId, occurredAt),
            _ => null,
        };
    }

    // The ids of an approved adjustment, or null for one not approved or lacking the least needed to find the payment.
    private static PaymentRefs? ApprovedAdjustmentRefs(JsonElement data)
    {
        var adjustmentId = data.TextOf("id");
        var transactionId = data.TextOf("transaction_id");

        if (adjustmentId is null || data.TextOf("action") is null || transactionId is null || data.TextOf("status") != "approved")
            return null;

        return new PaymentRefs(
            TransactionId: transactionId,
            SubscriptionId: data.TextOf("subscription_id"),
            CustomerId: data.TextOf("customer_id"),
            AdjustmentId: adjustmentId);
    }

    // The event's name and id, which every reason for the log starts with.
    private static string LabelOf(JsonElement root) =>
        $"{root.TextOf("event_type") ?? "(no event_type)"} {root.TextOf("event_id") ?? "(no event_id)"}";

    // On a transaction payload `id` is the transaction; the subscription and customer are their own fields.
    private static PaymentRefs RefsOf(JsonElement transaction) => new(
        TransactionId: transaction.TextOf("id"),
        SubscriptionId: transaction.TextOf("subscription_id"),
        CustomerId: transaction.TextOf("customer_id"));
}
