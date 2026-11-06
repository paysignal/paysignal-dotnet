namespace PaySignal.Log;

/// <summary>
/// Which deliveries a page of the log lists. One filter at a time, so a store can answer each from a single
/// key it wrote the entry under, with no scan. A provider's ids are its own, so a filter on one names the
/// provider too: two providers' ids never mix, and one provider's deliveries can be read without another's.
/// </summary>
public sealed record DeliveryFilter
{
    private DeliveryFilter(DeliveryFilterKind kind, string? provider, string? value, string? linkId)
    {
        Kind = kind;
        Provider = provider;
        Value = value;
        LinkId = linkId;
    }

    /// <summary>Every delivery, whatever its provider.</summary>
    public static DeliveryFilter All { get; } = new(DeliveryFilterKind.All, null, null, null);

    /// <summary>What the filter narrows to.</summary>
    public DeliveryFilterKind Kind { get; }

    /// <summary>
    /// The provider's name, as <see cref="WebhookLogEntry.Provider"/> holds it. Null for <see cref="All"/> and
    /// for <see cref="DeliveryFilterKind.Link"/>: a link names the app's own record, whatever paid for it.
    /// </summary>
    public string? Provider { get; }

    /// <summary>
    /// The id filtered on; for <see cref="DeliveryFilterKind.Link"/>, the link's type. Null for <see cref="All"/>
    /// and <see cref="DeliveryFilterKind.Provider"/>.
    /// </summary>
    public string? Value { get; }

    /// <summary>For <see cref="DeliveryFilterKind.Link"/>, the record's id, or null for every record of the type.</summary>
    public string? LinkId { get; }

    /// <summary>Every delivery from one provider.</summary>
    /// <param name="provider">The provider's name.</param>
    public static DeliveryFilter ByProvider(string provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        return new DeliveryFilter(DeliveryFilterKind.Provider, provider, null, null);
    }

    /// <summary>Deliveries linked to one record, or with no id, to any record of the type.</summary>
    /// <exception cref="ArgumentException">The type or id is not one <see cref="IWebhookDelivery.Link"/> accepts.</exception>
    public static DeliveryFilter ByLink(string type, string? id = null)
    {
        DeliveryLink.ValidateType(type, nameof(type));
        if (id is not null)
            DeliveryLink.ValidateId(id, nameof(id));

        return new DeliveryFilter(DeliveryFilterKind.Link, null, type, id);
    }

    /// <summary>Every attempt at one of a provider's events.</summary>
    public static DeliveryFilter ByEvent(string provider, string eventId) => Of(DeliveryFilterKind.Event, provider, eventId);

    /// <summary>Deliveries naming one of a provider's transactions.</summary>
    public static DeliveryFilter ByTransaction(string provider, string transactionId) => Of(DeliveryFilterKind.Transaction, provider, transactionId);

    /// <summary>Deliveries naming one of a provider's subscriptions.</summary>
    public static DeliveryFilter BySubscription(string provider, string subscriptionId) => Of(DeliveryFilterKind.Subscription, provider, subscriptionId);

    /// <summary>Deliveries naming one of a provider's customers.</summary>
    public static DeliveryFilter ByCustomer(string provider, string customerId) => Of(DeliveryFilterKind.Customer, provider, customerId);

    /// <summary>True when the filter selects <paramref name="entry"/>. For stores that hold entries in a list rather than under keys.</summary>
    public bool Matches(WebhookLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (Provider is not null && entry.Provider != Provider)
            return false;

        return Kind switch
        {
            DeliveryFilterKind.All or DeliveryFilterKind.Provider => true,
            DeliveryFilterKind.Link => entry.Links.Any(link => link.Type == Value && (LinkId is null || link.Id == LinkId)),
            DeliveryFilterKind.Event => entry.EventId == Value,
            DeliveryFilterKind.Transaction => entry.Refs?.TransactionId == Value,
            DeliveryFilterKind.Subscription => entry.Refs?.SubscriptionId == Value,
            DeliveryFilterKind.Customer => entry.Refs?.CustomerId == Value,
            _ => false,
        };
    }

    private static DeliveryFilter Of(DeliveryFilterKind kind, string provider, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return new DeliveryFilter(kind, provider, value, null);
    }
}
