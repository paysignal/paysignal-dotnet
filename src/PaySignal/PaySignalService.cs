namespace PaySignal;

/// <summary>Sends each of the app's calls to the provider it names, or to the default.</summary>
internal sealed class PaySignalService(ProviderResolver resolver) : IPaySignal
{
    public Task<CheckoutSession> CreateCheckoutAsync(
        CheckoutRequest request, string? provider = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return resolver.Resolve(provider).CreateCheckoutAsync(request, cancellationToken);
    }

    public Task<Uri> CreatePortalSessionAsync(
        PortalRequest request, string? provider = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return resolver.Resolve(provider).CreatePortalSessionAsync(request, cancellationToken);
    }

    public Task<PurchaseLookup> GetPurchaseAsync(
        string transactionId, string? provider = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);
        return resolver.Resolve(provider).GetPurchaseAsync(transactionId, cancellationToken);
    }

    public Task CancelSubscriptionAsync(
        string subscriptionId, string? provider = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);
        return resolver.Resolve(provider).CancelSubscriptionAsync(subscriptionId, cancellationToken);
    }
}
