using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace PaySignal.Stripe;

/// <summary>
/// Turns Stripe's event payloads, and the objects read for them, into signals. Everything that knows Stripe's event
/// names and field names lives here and in the provider, so nothing above this folder sees a Stripe string.
/// </summary>
/// <remarks>
/// Written against Stripe's API version <see cref="StripeApiClient.ApiVersion"/>: since 2025-03-31 an invoice names its
/// subscription under <c>parent.subscription_details</c>, a charge names no invoice, and an invoice line's subscription
/// is under <c>parent.subscription_item_details</c>.
/// </remarks>
internal static class StripeEvents
{
    public const string ProviderName = "stripe";

    // The keys the library stamps into a Checkout Session's metadata itself. Everything else in there is the app's.
    public const string SubjectKey = "subject";
    public const string ItemKey = "item";
    public const string SignatureKey = "signature";

    /// <summary>The <c>metadata</c> keys PaySignal stamps itself, which the app's own data may not use.</summary>
    public static readonly IReadOnlyList<string> ReservedKeys = [SubjectKey, ItemKey, SignatureKey];

    /// <summary>
    /// The events the provider turns into signals: the ones a webhook endpoint must be subscribed to, since Stripe never
    /// sends an endpoint an event it is not subscribed to.
    /// </summary>
    public static readonly IReadOnlyList<string> MappedEvents =
    [
        "checkout.session.completed",
        "checkout.session.async_payment_succeeded",
        "invoice.paid",
        "customer.subscription.updated",
        "customer.subscription.deleted",
        "charge.refunded",
        "charge.dispute.funds_withdrawn",
        "charge.dispute.funds_reinstated",
    ];

    // A Checkout Session buys something only in these modes; a setup session saves a card, and completes unpaid
    // or as no_payment_required with nothing bought.
    private static readonly string[] PurchaseModes = ["payment", "subscription"];

    // Paid, or nothing to pay: Stripe reports a trial and a 100% coupon as paid with a total of 0, and keeps
    // no_payment_required for a payment it puts off.
    private static readonly string[] PaidStatuses = ["paid", "no_payment_required"];

    /// <summary>The event's <c>data.object</c>, or null when it has none.</summary>
    public static JsonElement? ObjectOf(JsonElement root) => root.ObjectOf("data")?.ObjectOf("object");

    /// <summary>When Stripe made the event.</summary>
    public static DateTimeOffset? OccurredAt(JsonElement root) => root.TimeOf("created");

    /// <summary>
    /// The signal for an event that needs no call to Stripe: a renewal, a change to a subscription, its end. Null for
    /// any other event, and for one that lacks the fields it needs.
    /// </summary>
    /// <param name="root">The parsed body.</param>
    public static PaymentSignal? Read(JsonElement root)
    {
        if (ObjectOf(root) is not { } data)
            return null;

        var eventId = root.TextOf("id");
        var occurredAt = OccurredAt(root);

        return root.TextOf("type") switch
        {
            "invoice.paid" when data.TextOf("billing_reason") == "subscription_cycle" => ReadRenewal(data, eventId, occurredAt),

            // Where a customer switching off renewal shows up: customer.subscription.deleted does not arrive until
            // the period ends, up to a year later.
            "customer.subscription.updated" => ReadSubscriptionUpdated(data, eventId, occurredAt),
            "customer.subscription.deleted" => ReadSubscriptionDeleted(data, eventId, occurredAt),
            _ => null,
        };
    }

    /// <summary>
    /// Words for the log when <see cref="Read"/> returned null for an event that needs no call: which event it was, and
    /// why it raises nothing. Event names, ids and Stripe's own words only, never anything of the buyer's.
    /// </summary>
    /// <param name="root">The parsed body.</param>
    public static string WhyIgnored(JsonElement root)
    {
        if (ObjectOf(root) is not { } data)
            return $"{LabelOf(root)}: it has no data object.";

        var reason = root.TextOf("type") switch
        {
            "invoice.paid" when data.TextOf("billing_reason") == "subscription_cycle" =>
                "a renewal that names no subscription or no period end.",
            "invoice.paid" =>
                $"its billing_reason is {data.TextOf("billing_reason") ?? "missing"}, not subscription_cycle: a subscription's "
                + "first payment raises Purchased from its Checkout Session, and no other invoice is a renewal.",
            "customer.subscription.updated" or "customer.subscription.deleted" => "it names no subscription id.",
            _ => "it is not an event PaySignal maps.",
        };

        return $"{LabelOf(root)}: {reason}";
    }

    /// <summary>
    /// Why a Checkout Session delivered by a webhook can't be a purchase, read from the payload alone, before anything
    /// is read from Stripe; or null when it may be one, and its line items are worth reading.
    /// </summary>
    /// <param name="session">The session, as the event delivered it.</param>
    /// <param name="checkoutSigningKey">The key the app's checkouts are signed with.</param>
    public static string? WhyNotPurchase(JsonElement session, string? checkoutSigningKey)
    {
        if (session.TextOf("id") is null)
            return "it names no Checkout Session id.";

        if (WhyNotPurchaseMode(session) is { } mode)
            return mode;

        var status = session.TextOf("payment_status");
        if (status == "unpaid")
        {
            return "it completed unpaid, with a payment method that settles later: Purchased waits for its "
                + "checkout.session.async_payment_succeeded.";
        }

        if (status is null || !PaidStatuses.Contains(status, StringComparer.Ordinal))
            return $"its payment_status is {status ?? "missing"}, so nothing is paid for.";

        return WhyNotSigned(session, checkoutSigningKey, out _, out _, out _);
    }

    /// <summary>
    /// Reads a Checkout Session as a purchase, whether a webhook delivered it or it was read by id. The two paths race
    /// by design — whichever gets there first wins and the other dedupes — so they read the session the same way.
    /// </summary>
    /// <remarks>
    /// The session must have been read with its line items and its invoice expanded
    /// (<c>expand[]=line_items&amp;expand[]=invoice</c>): the prices it bought are what the signature is checked against,
    /// and a subscription's first invoice holds the end of the term it paid for. A webhook delivers neither. The
    /// metadata is taken only with the signature <c>CreateCheckoutAsync</c> stamped on it, which covers the subject,
    /// the item, the app data and the price: a session made elsewhere on the account, such as from a Payment Link,
    /// whose URL takes any <c>client_reference_id</c>, fails it.
    /// </remarks>
    /// <param name="session">The session, read with its line items and invoice.</param>
    /// <param name="checkoutSigningKey">The key the app's checkouts are signed with.</param>
    /// <param name="eventId">The event that delivered it, or null when it was read by id.</param>
    /// <param name="occurredAt">When that event happened, or null on the same terms.</param>
    /// <param name="purchase">The purchase, when it is one.</param>
    /// <param name="whyNot">When it is not, why, in words for the log: Stripe's own words and the setting's name only.</param>
    /// <returns>True when the session is a purchase from one of the app's own checkouts.</returns>
    public static bool TryReadPurchase(
        JsonElement session,
        string? checkoutSigningKey,
        string? eventId,
        DateTimeOffset? occurredAt,
        [NotNullWhen(true)] out Purchased? purchase,
        [NotNullWhen(false)] out string? whyNot)
    {
        purchase = null;

        if (session.TextOf("id") is not { } sessionId)
        {
            whyNot = "it names no Checkout Session id.";
            return false;
        }

        if (WhyNotPurchaseMode(session) is { } mode)
        {
            whyNot = mode;
            return false;
        }

        if (WhyNotSigned(session, checkoutSigningKey, out var subject, out var item, out var signature) is { } unsigned)
        {
            whyNot = unsigned;
            return false;
        }

        var appData = AppDataOf(session.ObjectOf("metadata")!.Value);
        var priceIds = PriceIdsOf(session);
        if (!priceIds.Any(priceId => CheckoutSignature.Verifies(signature!, checkoutSigningKey!, priceId, subject!, item!, appData)))
        {
            whyNot = $"its {SignatureKey} does not verify with this app's CheckoutSigningKey against its metadata and the prices it bought: "
                + "the metadata was changed after checkout, it paid for another price, or it was signed with another key.";
            return false;
        }

        var subscriptionId = session.IdOf("subscription");
        purchase = new Purchased(
            ProviderName,
            new PaymentRefs(TransactionId: sessionId, SubscriptionId: subscriptionId, CustomerId: session.IdOf("customer")),
            subject!,
            item!,
            appData,
            // The end of the term the first invoice paid for, the trial's for a trial: Stripe's own, and unlike the
            // subscription's current period, the same whenever it is read.
            TermEndsAt: session.TextOf("mode") == "subscription" && session.ObjectOf("invoice") is { } invoice ? PeriodEndOf(invoice) : null,
            EventId: eventId,
            OccurredAt: occurredAt)
        {
            PriceIds = priceIds,
            // A promotion code is applied as its coupon, which Stripe names beside it.
            DiscountId = session.ArrayOf("discounts").Select(discount => discount.IdOf("coupon")).OfType<string>().FirstOrDefault(),
        };
        whyNot = null;
        return true;
    }

    /// <summary>
    /// Whether Stripe has taken payment for a Checkout Session, or found nothing to take, and made what it bought, so
    /// that a purchase read from it is the one its webhook raises. A session that completed unpaid, with a payment
    /// method that settles later, counts once Stripe reports it paid.
    /// </summary>
    /// <param name="session">The session.</param>
    public static bool IsPaidFor(JsonElement session) =>
        session.TextOf("status") == "complete"
        && session.TextOf("payment_status") is { } status
        && PaidStatuses.Contains(status, StringComparer.Ordinal);

    /// <summary>
    /// The subscription an invoice was for. Since 2025-03-31 it is under <c>parent.subscription_details</c>, no longer
    /// on the invoice itself.
    /// </summary>
    public static string? SubscriptionOf(JsonElement invoice) =>
        invoice.ObjectOf("parent")?.ObjectOf("subscription_details")?.IdOf("subscription");

    /// <summary>The event's name and id, which every reason for the log starts with.</summary>
    public static string LabelOf(JsonElement root) =>
        $"{root.TextOf("type") ?? "(no type)"} {root.TextOf("id") ?? "(no id)"}";

    private static string? WhyNotPurchaseMode(JsonElement session)
    {
        var mode = session.TextOf("mode");
        return mode is not null && PurchaseModes.Contains(mode, StringComparer.Ordinal)
            ? null
            : $"its mode is {mode ?? "missing"}, not payment or subscription, so it bought nothing.";
    }

    // Why the session's metadata isn't one PaySignal signed, or null when it carries a subject, an item and a
    // signature and there is a key to check them with. Setting names and Stripe's words only, never the metadata.
    private static string? WhyNotSigned(
        JsonElement session, string? checkoutSigningKey, out string? subject, out string? item, out string? signature)
    {
        var metadata = session.ObjectOf("metadata");
        subject = metadata?.TextOf(SubjectKey);
        item = metadata?.TextOf(ItemKey);
        signature = metadata?.TextOf(SignatureKey);

        if (subject is null || item is null)
            return $"its metadata does not carry both {SubjectKey} and {ItemKey}, so it did not come from a PaySignal checkout.";

        if (string.IsNullOrWhiteSpace(checkoutSigningKey))
            return "CheckoutSigningKey is not set, so the purchase cannot be verified.";

        if (signature is null)
        {
            return $"its metadata carries no {SignatureKey}, so it did not come from a checkout this app signed: it was made "
                + "elsewhere on the account, such as from a Payment Link or by another app.";
        }

        return null;
    }

    // The app's own keys: every text value but the ones PaySignal stamps. Stripe's metadata holds text only.
    private static Dictionary<string, string> AppDataOf(JsonElement metadata)
    {
        var appData = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in metadata.EnumerateObject())
        {
            if (ReservedKeys.Contains(property.Name, StringComparer.Ordinal) || property.Value.ValueKind != JsonValueKind.String)
                continue;

            appData[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        return appData;
    }

    // Each price the session bought, once, in Stripe's order. Only on a session read with its line items expanded.
    private static IReadOnlyList<string> PriceIdsOf(JsonElement session) =>
        session.ListOf("line_items")
            .Select(line => line.IdOf("price"))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

    // The latest period end among an invoice's subscription lines: the end of the term the invoice paid for. A line
    // for a one-off item added to the invoice has no subscription and doesn't count.
    private static DateTimeOffset? PeriodEndOf(JsonElement invoice)
    {
        var ends = invoice.ListOf("lines")
            .Where(line => line.ObjectOf("parent")?.TextOf("type") == "subscription_item_details")
            .Select(line => line.ObjectOf("period")?.TimeOf("end"))
            .OfType<DateTimeOffset>()
            .ToList();

        return ends.Count == 0 ? null : ends.Max();
    }

    /// <summary>
    /// A renewal: an invoice paid for a subscription's next period. Its period end is its subscription lines', which
    /// are in the payload.
    /// </summary>
    private static Renewed? ReadRenewal(JsonElement invoice, string? eventId, DateTimeOffset? occurredAt)
    {
        var subscriptionId = SubscriptionOf(invoice);
        if (invoice.TextOf("id") is not { } invoiceId || subscriptionId is null || PeriodEndOf(invoice) is not { } periodEndsAt)
            return null;

        return new Renewed(
            ProviderName,
            new PaymentRefs(TransactionId: invoiceId, SubscriptionId: subscriptionId, CustomerId: invoice.IdOf("customer")),
            periodEndsAt,
            eventId,
            occurredAt);
    }

    /// <summary>
    /// Whether the subscription is still set to renew, from its current state rather than what changed, so a
    /// redelivered or late event says the same, and a cancellation withdrawn corrects itself.
    /// </summary>
    /// <remarks>
    /// Only an <c>active</c> or <c>trialing</c> subscription renews, and only while no end is set on it — neither
    /// <c>cancel_at_period_end</c>, which the customer portal sets, nor a <c>cancel_at</c> date — and its payment
    /// collection isn't paused. A <c>past_due</c>, <c>unpaid</c>, <c>paused</c> or <c>canceled</c> one won't renew as
    /// things stand.
    /// </remarks>
    private static RenewalChanged? ReadSubscriptionUpdated(JsonElement subscription, string? eventId, DateTimeOffset? occurredAt)
    {
        if (subscription.TextOf("id") is not { } subscriptionId)
            return null;

        var willRenew = subscription.TextOf("status") is "active" or "trialing"
            && !subscription.IsTrue("cancel_at_period_end")
            && subscription.IsNull("cancel_at")
            && subscription.IsNull("pause_collection");

        return new RenewalChanged(
            ProviderName,
            new PaymentRefs(SubscriptionId: subscriptionId, CustomerId: subscription.IdOf("customer")),
            willRenew,
            eventId,
            occurredAt);
    }

    private static Ended? ReadSubscriptionDeleted(JsonElement subscription, string? eventId, DateTimeOffset? occurredAt)
    {
        if (subscription.TextOf("id") is not { } subscriptionId)
            return null;

        return new Ended(
            ProviderName,
            new PaymentRefs(SubscriptionId: subscriptionId, CustomerId: subscription.IdOf("customer")),
            eventId,
            occurredAt);
    }
}
