namespace PaySignal.Tests.TestSupport;

/// <summary>A provider whose webhook outcome is set by the test, and which records the calls made to it.</summary>
internal sealed class FakePaymentProvider(string name = "fake") : IPaymentProvider
{
    public string Name { get; } = name;

    public WebhookOutcome Outcome { get; set; } = WebhookOutcome.Accepted();

    /// <summary>Thrown by the webhook read instead of returning <see cref="Outcome"/>, when set.</summary>
    public Exception? ReadFailure { get; set; }

    public List<CheckoutRequest> CheckoutRequests { get; } = [];

    public List<PortalRequest> PortalRequests { get; } = [];

    public List<string> PurchaseLookups { get; } = [];

    public List<string> Cancellations { get; } = [];

    public Task<WebhookOutcome> ReadWebhookAsync(
        WebhookRequest request, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        ReadFailure is null ? Task.FromResult(Outcome) : Task.FromException<WebhookOutcome>(ReadFailure);

    public Task<CheckoutSession> CreateCheckoutAsync(
        CheckoutRequest request, CancellationToken cancellationToken = default)
    {
        CheckoutRequests.Add(request);
        return Task.FromResult(new CheckoutSession($"txn-from-{Name}", null));
    }

    public Task<Uri> CreatePortalSessionAsync(PortalRequest request, CancellationToken cancellationToken = default)
    {
        PortalRequests.Add(request);
        return Task.FromResult(new Uri($"https://{Name}.test/portal"));
    }

    public Task<PurchaseLookup> GetPurchaseAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        PurchaseLookups.Add(transactionId);
        return Task.FromResult(new PurchaseLookup(false, null));
    }

    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default)
    {
        Cancellations.Add(subscriptionId);
        return Task.CompletedTask;
    }
}
