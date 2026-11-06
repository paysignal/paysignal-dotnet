namespace PaySignal;

/// <summary>
/// A transaction read directly from the provider, for the fallback where the buyer's return
/// races the webhook.
/// </summary>
/// <param name="IsCompleted">
/// Whether the provider has taken payment and set up what it bought, such as its subscription, so that
/// <paramref name="Purchase"/> carries everything the webhook's <see cref="Purchased"/> will. True as soon as
/// both hold, which can be a moment before the provider has finished processing the transaction and sent
/// that webhook.
/// </param>
/// <param name="Purchase">
/// What the transaction says it was bought for, exactly as <see cref="Purchased"/> would have
/// been raised from the webhook — present whenever the transaction is one of the app's signed
/// checkouts, paid or not, so the app can check it belongs to the caller before it says anything
/// about it. Null for a transaction that did not come from one of the app's checkouts, or whose
/// signature does not verify.
/// </param>
public sealed record PurchaseLookup(bool IsCompleted, Purchased? Purchase);
