namespace PaySignal;

/// <summary>
/// What a provider made of a webhook: refused, or verified and turned into at most one signal.
/// A verified webhook that raises none is <see cref="Ignored"/>, and says why. One whose reading
/// failed after its event was known is <see cref="Failed"/>.
/// </summary>
public sealed class WebhookOutcome
{
    private WebhookOutcome(WebhookRejection? rejection, string? detail, PaymentSignal? signal, Exception? failure = null)
    {
        Rejection = rejection;
        Detail = detail;
        Signal = signal;
        Failure = failure;
    }

    /// <summary>Why the webhook was refused, or null if it was verified.</summary>
    public WebhookRejection? Rejection { get; }

    /// <summary>
    /// Words for the log. For a refusal they point at the fix — how stale the timestamp was, or
    /// which setting is missing. For an ignored event they say which event it was and why it raised
    /// nothing. Never contains the signature, and never any of the body beyond event names and ids.
    /// </summary>
    public string? Detail { get; }

    /// <summary>The signal the event maps to. Null when the event is verified but not one the app hears about.</summary>
    public PaymentSignal? Signal { get; }

    /// <summary>
    /// Why reading a verified webhook failed, such as a call to the provider it needed being refused, or null
    /// when it didn't. The receiver logs the delivery as failed, naming the event, then throws it.
    /// </summary>
    public Exception? Failure { get; }

    /// <summary>True when the webhook was refused and must not be acted on.</summary>
    public bool IsRejected => Rejection is not null;

    /// <summary>The provider's id for the event, once <see cref="WithEvent"/> named it. Null on a refusal.</summary>
    public string? EventId { get; private init; }

    /// <summary>The provider's own name for the event, such as <c>transaction.completed</c>. Null on the same terms as <see cref="EventId"/>.</summary>
    public string? EventType { get; private init; }

    /// <summary>When the provider says the event happened. Null on the same terms as <see cref="EventId"/>.</summary>
    public DateTimeOffset? OccurredAt { get; private init; }

    /// <summary>A webhook that failed verification.</summary>
    public static WebhookOutcome Rejected(WebhookRejection rejection, string detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        return new WebhookOutcome(rejection, detail, signal: null);
    }

    /// <summary>A verified webhook, with the signal it maps to if there is one.</summary>
    public static WebhookOutcome Accepted(PaymentSignal? signal = null) =>
        new(rejection: null, detail: null, signal);

    /// <summary>
    /// A verified webhook that raises no signal. Acknowledged all the same, so the provider does not
    /// redeliver it; the detail is what tells the person reading the log why nothing happened.
    /// </summary>
    /// <param name="detail">Which event it was and why it raises nothing.</param>
    public static WebhookOutcome Ignored(string detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        return new WebhookOutcome(rejection: null, detail, signal: null);
    }

    /// <summary>
    /// A verified webhook whose reading failed, as when a call to the provider it needed was refused or not
    /// answered. Returned rather than thrown, so that <see cref="WithEvent"/> can name the event first: the
    /// receiver logs the delivery as failed under that event, then throws <paramref name="failure"/>, so the
    /// webhook answers 500 and the provider delivers it again.
    /// </summary>
    /// <param name="failure">What went wrong, thrown on to the host as it is.</param>
    public static WebhookOutcome Failed(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return new WebhookOutcome(rejection: null, detail: null, signal: null, failure);
    }

    /// <summary>
    /// The same outcome, naming the event it was read from, for the delivery log. A provider calls it on
    /// every verified webhook, whether it raised a signal or not, since an ignored event is the one a person
    /// most needs to find by id.
    /// </summary>
    /// <param name="eventId">The provider's id for the event.</param>
    /// <param name="eventType">The provider's own name for the event.</param>
    /// <param name="occurredAt">When the provider says the event happened.</param>
    /// <exception cref="InvalidOperationException">The outcome is a refusal, whose body is unverified and is not read.</exception>
    public WebhookOutcome WithEvent(string? eventId, string? eventType, DateTimeOffset? occurredAt)
    {
        if (IsRejected)
            throw new InvalidOperationException("A refused webhook's body is unverified, so no event is read from it.");

        return new WebhookOutcome(Rejection, Detail, Signal, Failure)
        {
            EventId = eventId,
            EventType = eventType,
            OccurredAt = occurredAt,
        };
    }
}
