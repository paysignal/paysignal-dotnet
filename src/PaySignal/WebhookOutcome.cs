namespace PaySignal;

/// <summary>
/// What a provider made of a webhook: refused, or verified and turned into at most one signal.
/// A verified webhook that raises none is <see cref="Ignored"/>, and says why.
/// </summary>
public sealed class WebhookOutcome
{
    private WebhookOutcome(WebhookRejection? rejection, string? detail, PaymentSignal? signal)
    {
        Rejection = rejection;
        Detail = detail;
        Signal = signal;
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

    /// <summary>True when the webhook was refused and must not be acted on.</summary>
    public bool IsRejected => Rejection is not null;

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
}
