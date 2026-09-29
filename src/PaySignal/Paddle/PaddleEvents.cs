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
    public const string PlanKey = "plan";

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
    public static PaymentSignal? Read(JsonElement root)
    {
        if (root.ObjectOf("data") is not { } data)
            return null;

        var eventId = root.TextOf("event_id");
        var occurredAt = root.TimeOf("occurred_at");

        return root.TextOf("event_type") switch
        {
            "transaction.completed" => ReadTransaction(data, eventId, occurredAt),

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
    public static string WhyIgnored(JsonElement root)
    {
        var eventType = root.TextOf("event_type");
        var label = $"{eventType ?? "(no event_type)"} {root.TextOf("event_id") ?? "(no event_id)"}";

        if (root.ObjectOf("data") is not { } data)
            return $"{label}: it has no data object.";

        var reason = eventType switch
        {
            "transaction.completed" when data.TextOf("origin") == "subscription_recurring" =>
                "a renewal that names no subscription_id or no billing_period.ends_at.",
            "transaction.completed" =>
                $"its custom_data does not carry both {SubjectKey} and {PlanKey}, so it did not come from a PaySignal checkout.",
            "subscription.updated" or "subscription.canceled" =>
                "it names no subscription id.",
            "adjustment.created" or "adjustment.updated" =>
                "it is not an approved full refund, chargeback or chargeback reversal, or it lacks an id "
                + $"(status {data.TextOf("status") ?? "none"}, action {data.TextOf("action") ?? "none"}, type {data.TextOf("type") ?? "none"}).",
            _ => "it is not an event PaySignal maps.",
        };

        return $"{label}: {reason}";
    }

    /// <summary>
    /// Reads a transaction as a purchase, whether it arrived by webhook or was fetched by id.
    /// The two paths race by design — whichever gets there first wins and the other dedupes — so
    /// they must read a payload identically, or a renewal would reactivate or duplicate depending
    /// on which won. One reader means they cannot disagree.
    /// </summary>
    /// <returns>
    /// False for a transaction that did not come from one of the app's checkouts: it carries no
    /// subject and plan, which is what the library stamps into <c>custom_data</c>.
    /// </returns>
    public static bool TryReadPurchase(
        JsonElement transaction,
        string? eventId,
        DateTimeOffset? occurredAt,
        [NotNullWhen(true)] out Purchased? purchase)
    {
        purchase = null;

        if (transaction.ObjectOf("custom_data") is not { } customData)
            return false;

        var subject = customData.TextOf(SubjectKey);
        var plan = customData.TextOf(PlanKey);
        if (subject is null || plan is null)
            return false;

        var appData = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in customData.EnumerateObject())
        {
            if (property.Name is SubjectKey or PlanKey || property.Value.ValueKind != JsonValueKind.String)
                continue;

            appData[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        purchase = new Purchased(
            ProviderName,
            RefsOf(transaction),
            subject,
            plan,
            appData,
            // Paddle's own term end for the period just purchased: authoritative, and better than
            // any length an app computes. Absent on a one-off transaction.
            TermEndsAt: transaction.ObjectOf("billing_period")?.TimeOf("ends_at"),
            EventId: eventId,
            OccurredAt: occurredAt);
        return true;
    }

    private static PaymentSignal? ReadTransaction(JsonElement data, string? eventId, DateTimeOffset? occurredAt)
    {
        if (data.TextOf("origin") == "subscription_recurring")
            return ReadRenewal(data, eventId, occurredAt);

        return TryReadPurchase(data, eventId, occurredAt, out var purchase) ? purchase : null;
    }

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
    /// Whether the subscription is still set to renew, from the event's current
    /// <c>scheduled_change</c>. Reading the current value rather than a transition makes
    /// redelivery harmless, and lets a cancellation removed on Paddle's side correct itself.
    /// </summary>
    private static RenewalChanged? ReadSubscriptionUpdated(JsonElement data, string? eventId, DateTimeOffset? occurredAt)
    {
        if (data.TextOf("id") is not { } subscriptionId)
            return null;

        var cancelScheduled = data.ObjectOf("scheduled_change")?.TextOf("action") == "cancel";

        return new RenewalChanged(
            ProviderName,
            new PaymentRefs(SubscriptionId: subscriptionId, CustomerId: data.TextOf("customer_id")),
            WillRenew: !cancelScheduled,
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
    /// Only a full refund takes a payment back; a partial one is a correction to part of a charge.
    /// A chargeback disputes the charge as a whole, so only one explicitly marked partial is left
    /// alone, and one naming no type is taken as the full charge it almost always is.
    /// </remarks>
    private static PaymentSignal? ReadAdjustment(JsonElement data, string? eventId, DateTimeOffset? occurredAt)
    {
        var adjustmentId = data.TextOf("id");
        var action = data.TextOf("action");
        var status = data.TextOf("status");
        var transactionId = data.TextOf("transaction_id");

        // The least needed to find the payment. Anything less is dropped.
        if (adjustmentId is null || action is null || status is null || transactionId is null || status != "approved")
            return null;

        var refs = new PaymentRefs(
            TransactionId: transactionId,
            SubscriptionId: data.TextOf("subscription_id"),
            CustomerId: data.TextOf("customer_id"),
            AdjustmentId: adjustmentId);
        var type = data.TextOf("type");

        return action switch
        {
            "refund" when type == "full" => new Refunded(ProviderName, refs, eventId, occurredAt),
            "chargeback" when type != "partial" => new ChargedBack(ProviderName, refs, eventId, occurredAt),
            "chargeback_reverse" => new ChargebackReversed(ProviderName, refs, eventId, occurredAt),
            _ => null,
        };
    }

    // On a transaction payload `id` is the transaction; the subscription and customer are their own fields.
    private static PaymentRefs RefsOf(JsonElement transaction) => new(
        TransactionId: transaction.TextOf("id"),
        SubscriptionId: transaction.TextOf("subscription_id"),
        CustomerId: transaction.TextOf("customer_id"));
}
