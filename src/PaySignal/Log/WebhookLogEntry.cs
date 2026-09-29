namespace PaySignal.Log;

/// <summary>
/// One webhook delivery attempt, as the delivery log keeps it. A failed attempt and its retry are two
/// entries: nothing is updated in place. Ids and codes only — never the body, a signature, an email or an
/// amount.
/// </summary>
/// <param name="Id">Unique to the entry; made when the delivery arrives.</param>
/// <param name="Provider">The provider's name, or the route's provider segment when it names none that is registered.</param>
/// <param name="ReceivedAt">When the delivery arrived.</param>
/// <param name="Outcome">How it ended.</param>
public sealed record WebhookLogEntry(string Id, string Provider, DateTimeOffset ReceivedAt, DeliveryOutcome Outcome)
{
    /// <summary>The provider's id for the event. Null for a rejected delivery, whose body is not read.</summary>
    public string? EventId { get; init; }

    /// <summary>The provider's own name for the event, such as <c>transaction.completed</c>. Null on the same terms as <see cref="EventId"/>.</summary>
    public string? EventType { get; init; }

    /// <summary>When the provider says the event happened. Null on the same terms as <see cref="EventId"/>.</summary>
    public DateTimeOffset? OccurredAt { get; init; }

    /// <summary>Why a rejected delivery was refused. Null for any other outcome.</summary>
    public WebhookRejection? Rejection { get; init; }

    /// <summary>The signal the event raised, by its type name, such as <c>Purchased</c>. Null when it raised none.</summary>
    public string? Signal { get; init; }

    /// <summary>The provider's ids for the payment, from the signal. Null when it raised none.</summary>
    public PaymentRefs? Refs { get; init; }

    /// <summary>
    /// Words for a person: for a rejection, what to fix; for an ignored event, why it raised nothing. The
    /// same text the app's own log line carries.
    /// </summary>
    public string? Detail { get; init; }

    /// <summary>How each handler went, in the order they ran. Empty when no signal was raised or none was registered.</summary>
    public IReadOnlyList<HandlerOutcome> Handlers { get; init; } = [];

    /// <summary>The app's own records the handlers linked this delivery to.</summary>
    public IReadOnlyList<DeliveryLink> Links { get; init; } = [];
}
