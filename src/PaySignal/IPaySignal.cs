namespace PaySignal;

/// <summary>
/// The calls an app makes to its payment provider. They are services, not routes: who may buy,
/// who may manage billing and whether a transaction belongs to the caller are the app's own
/// checks, made before it calls these.
/// </summary>
/// <remarks>
/// Each call takes an optional provider name. Without one it uses <c>PaySignal:Provider</c>, or
/// the only registered provider. A customer belongs to one provider, so an app with several
/// saves <see cref="PaymentSignal.Provider"/> next to the ids it takes from a signal and passes
/// it back here.
/// </remarks>
public interface IPaySignal
{
    /// <summary>
    /// Sets up a checkout, signed so that its payment can raise <see cref="Purchased"/>, and returns the transaction
    /// and, if the provider supplied one, where to send the buyer.
    /// </summary>
    /// <exception cref="PaySignalException">No such provider, or the provider is not configured or refused the request.</exception>
    /// <exception cref="TaskCanceledException">
    /// The provider didn't answer within the client's time limit, or <paramref name="cancellationToken"/> was cancelled.
    /// </exception>
    Task<CheckoutSession> CreateCheckoutAsync(
        CheckoutRequest request, string? provider = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the URL of the provider's customer portal for a buyer: the page of the one subscription the request
    /// names, where the provider has one, or the portal's overview.
    /// </summary>
    /// <exception cref="PaySignalException">No such provider, or the provider is not configured or refused the request.</exception>
    /// <exception cref="TaskCanceledException">
    /// The provider didn't answer within the client's time limit, or <paramref name="cancellationToken"/> was cancelled.
    /// </exception>
    Task<Uri> CreatePortalSessionAsync(
        PortalRequest request, string? provider = null, CancellationToken cancellationToken = default);

    /// <summary>Reads a transaction from the provider, for the fallback where the buyer's return races the webhook.</summary>
    /// <exception cref="PaySignalException">No such provider, or the provider is not configured or refused the request.</exception>
    /// <exception cref="TaskCanceledException">
    /// The provider didn't answer within the client's time limit, or <paramref name="cancellationToken"/> was cancelled.
    /// </exception>
    Task<PurchaseLookup> GetPurchaseAsync(
        string transactionId, string? provider = null, CancellationToken cancellationToken = default);

    /// <summary>Cancels a subscription immediately. A subscription already cancelled is left alone.</summary>
    /// <exception cref="PaySignalException">No such provider, or the provider is not configured or refused the request.</exception>
    /// <exception cref="TaskCanceledException">
    /// The provider didn't answer within the client's time limit, or <paramref name="cancellationToken"/> was cancelled.
    /// </exception>
    Task CancelSubscriptionAsync(
        string subscriptionId, string? provider = null, CancellationToken cancellationToken = default);
}
