namespace PaySignal.Log;

/// <summary>What a <see cref="DeliveryFilter"/> narrows the delivery log to.</summary>
public enum DeliveryFilterKind
{
    /// <summary>Every delivery.</summary>
    All,

    /// <summary>Deliveries linked to one of the app's records, or to any record of one type.</summary>
    Link,

    /// <summary>Every attempt at one provider event.</summary>
    Event,

    /// <summary>Deliveries naming one transaction.</summary>
    Transaction,

    /// <summary>Deliveries naming one subscription.</summary>
    Subscription,

    /// <summary>Deliveries naming one of the provider's customers.</summary>
    Customer,
}
