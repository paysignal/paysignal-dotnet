namespace PaySignal;

/// <summary>What the app asks a provider for when it wants to send a buyer to manage their billing.</summary>
/// <param name="CustomerId">The provider's id for the buyer, from <see cref="PaymentRefs.CustomerId"/>.</param>
/// <param name="SubscriptionIds">
/// The subscriptions to open the portal on, for providers that can deep-link to them. Others ignore it.
/// </param>
/// <param name="ReturnUrl">Where the portal's back link leads, on providers that offer one.</param>
public sealed record PortalRequest(
    string CustomerId,
    IReadOnlyList<string>? SubscriptionIds = null,
    Uri? ReturnUrl = null);
