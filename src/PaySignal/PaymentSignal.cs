namespace PaySignal;

/// <summary>
/// Something that happened to a payment, in terms that do not depend on which provider reported
/// it. An app subscribes to the kinds it cares about with <see cref="IPaymentHandler{TSignal}"/>.
/// </summary>
/// <param name="Provider">Which provider reported it, as named by <see cref="IPaymentProvider.Name"/>.</param>
/// <param name="Refs">The provider's identifiers for the payment.</param>
/// <param name="EventId">
/// The provider's id for the event that produced the signal. Null when the signal came from
/// reading a transaction directly rather than from a webhook.
/// </param>
/// <param name="OccurredAt">When the provider says it happened. Null on the same terms as <paramref name="EventId"/>.</param>
public abstract record PaymentSignal(
    string Provider,
    PaymentRefs Refs,
    string? EventId = null,
    DateTimeOffset? OccurredAt = null);
