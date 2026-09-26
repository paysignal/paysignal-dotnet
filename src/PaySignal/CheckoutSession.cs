namespace PaySignal;

/// <summary>A checkout the provider has set up, ready for the buyer to be sent to.</summary>
/// <param name="TransactionId">The provider's id for the transaction the buyer will pay.</param>
/// <param name="CheckoutUrl">
/// Where to send the buyer, if the provider supplied a URL. Null when it did not, which the app
/// reports rather than redirecting nowhere.
/// </param>
public sealed record CheckoutSession(string TransactionId, string? CheckoutUrl);
