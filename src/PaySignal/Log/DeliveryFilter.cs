namespace PaySignal.Log;

/// <summary>
/// Which deliveries a page of the log lists. One filter at a time, so a store can answer each from a single
/// key it wrote the entry under, with no scan.
/// </summary>
public sealed record DeliveryFilter
{
    private DeliveryFilter(DeliveryFilterKind kind, string? value, string? linkId)
    {
        Kind = kind;
        Value = value;
        LinkId = linkId;
    }

    /// <summary>Every delivery.</summary>
    public static DeliveryFilter All { get; } = new(DeliveryFilterKind.All, null, null);

    /// <summary>What the filter narrows to.</summary>
    public DeliveryFilterKind Kind { get; }

    /// <summary>The id filtered on; for <see cref="DeliveryFilterKind.Link"/>, the link's type. Null for <see cref="All"/>.</summary>
    public string? Value { get; }

    /// <summary>For <see cref="DeliveryFilterKind.Link"/>, the record's id, or null for every record of the type.</summary>
    public string? LinkId { get; }

    /// <summary>Deliveries linked to one record, or with no id, to any record of the type.</summary>
    /// <exception cref="ArgumentException">The type or id is not one <see cref="IWebhookDelivery.Link"/> accepts.</exception>
    public static DeliveryFilter ByLink(string type, string? id = null)
    {
        DeliveryLink.ValidateType(type, nameof(type));
        if (id is not null)
            DeliveryLink.ValidateId(id, nameof(id));

        return new DeliveryFilter(DeliveryFilterKind.Link, type, id);
    }

    /// <summary>Every attempt at one provider event.</summary>
    public static DeliveryFilter ByEvent(string eventId) => Of(DeliveryFilterKind.Event, eventId);

    /// <summary>Deliveries naming one transaction.</summary>
    public static DeliveryFilter ByTransaction(string transactionId) => Of(DeliveryFilterKind.Transaction, transactionId);

    /// <summary>Deliveries naming one subscription.</summary>
    public static DeliveryFilter BySubscription(string subscriptionId) => Of(DeliveryFilterKind.Subscription, subscriptionId);

    /// <summary>Deliveries naming one of the provider's customers.</summary>
    public static DeliveryFilter ByCustomer(string customerId) => Of(DeliveryFilterKind.Customer, customerId);

    /// <summary>True when the filter selects <paramref name="entry"/>. For stores that hold entries in a list rather than under keys.</summary>
    public bool Matches(WebhookLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return Kind switch
        {
            DeliveryFilterKind.All => true,
            DeliveryFilterKind.Link => entry.Links.Any(link => link.Type == Value && (LinkId is null || link.Id == LinkId)),
            DeliveryFilterKind.Event => entry.EventId == Value,
            DeliveryFilterKind.Transaction => entry.Refs?.TransactionId == Value,
            DeliveryFilterKind.Subscription => entry.Refs?.SubscriptionId == Value,
            DeliveryFilterKind.Customer => entry.Refs?.CustomerId == Value,
            _ => false,
        };
    }

    private static DeliveryFilter Of(DeliveryFilterKind kind, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return new DeliveryFilter(kind, value, null);
    }
}
