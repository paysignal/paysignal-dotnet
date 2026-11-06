namespace PaySignal.Log;

/// <summary>What a <see cref="DeliveryFilter"/> narrows the delivery log to.</summary>
public enum DeliveryFilterKind
{
    /// <summary>Every delivery.</summary>
    All,

    /// <summary>Every delivery from one provider.</summary>
    Provider,

    /// <summary>Deliveries linked to one of the app's records, or to any record of one type.</summary>
    Link,

    /// <summary>Every attempt at one of a provider's events.</summary>
    Event,

    /// <summary>Deliveries naming one of a provider's transactions.</summary>
    Transaction,

    /// <summary>Deliveries naming one of a provider's subscriptions.</summary>
    Subscription,

    /// <summary>Deliveries naming one of a provider's customers.</summary>
    Customer,
}
