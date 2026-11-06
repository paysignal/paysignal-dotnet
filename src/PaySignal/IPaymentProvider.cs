namespace PaySignal;

/// <summary>
/// What a payment provider's package implements. Everything that names the provider — its
/// signature scheme, its event names, its API — stays behind this interface; above it there are
/// only signals and <see cref="PaymentRefs"/>.
/// </summary>
/// <remarks>
/// Apps do not call this directly. They use <see cref="IPaySignal"/>, which picks the provider,
/// and register handlers for the signals it raises.
/// </remarks>
public interface IPaymentProvider
{
    /// <summary>
    /// The provider's name in lower case, for example <c>paddle</c>. It is the last segment of the
    /// webhook route and the <see cref="PaymentSignal.Provider"/> on every signal it raises.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Verifies a webhook and turns the event into at most one signal. Async because a provider may
    /// need to call its own API for what the event leaves out, such as how much of a payment its
    /// refunds give back.
    /// </summary>
    /// <param name="request">The delivery as received.</param>
    /// <param name="now">The current time, for the signature's timestamp check.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// A rejection, or a verified event with the signal it maps to, if any. When a call the read needs
    /// fails after the event is known, <see cref="WebhookOutcome.Failed"/> naming the event, so the
    /// delivery log can find the failed attempt by it; a read that throws instead is logged without it.
    /// </returns>
    Task<WebhookOutcome> ReadWebhookAsync(
        WebhookRequest request, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Sets up a checkout for a buyer to pay.</summary>
    /// <exception cref="PaySignalException">The provider is not configured or refused the request.</exception>
    Task<CheckoutSession> CreateCheckoutAsync(
        CheckoutRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a session on the provider's customer portal and returns where to send the buyer: the page of the one
    /// subscription the request names, where the provider has one, or the portal's overview.
    /// </summary>
    /// <exception cref="PaySignalException">The provider is not configured or refused the request.</exception>
    Task<Uri> CreatePortalSessionAsync(
        PortalRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one transaction, through the same code that reads a webhook, so the two cannot
    /// disagree about what a payload means.
    /// </summary>
    /// <exception cref="PaySignalException">The provider is not configured or refused the request.</exception>
    Task<PurchaseLookup> GetPurchaseAsync(
        string transactionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels a subscription immediately. Safe to repeat: one the provider already has cancelled
    /// is left alone, because a redelivered webhook asks again.
    /// </summary>
    /// <exception cref="PaySignalException">The provider is not configured or refused the request.</exception>
    Task CancelSubscriptionAsync(
        string subscriptionId, CancellationToken cancellationToken = default);
}
