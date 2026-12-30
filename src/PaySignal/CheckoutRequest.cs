namespace PaySignal;

/// <summary>What the app asks a provider to set up for a buyer to pay for.</summary>
/// <param name="PriceId">The provider's id for the price being bought. The app keeps its own catalogue of these.</param>
/// <param name="Subject">
/// The app's id for the buyer. It comes back on <see cref="Purchased"/>, and providers keep it, so
/// it must be opaque: no email address, no name.
/// </param>
/// <param name="Item">The app's id for what is being bought. Comes back on <see cref="Purchased"/>.</param>
/// <param name="AppData">
/// Extra string key/values to carry through the purchase and get back on <see cref="Purchased"/>.
/// The keys <c>subject</c>, <c>item</c> and <c>signature</c> are reserved. Same rule as the subject: nothing
/// personal. Signed with the subject, the item and the price, so what comes back is what was sent.
/// </param>
/// <param name="ReturnUrl">
/// Where the provider sends the buyer after paying, for providers that redirect from their own
/// page. Providers whose checkout opens on the app's checkout page ignore it: that page sends the
/// buyer back itself.
/// </param>
/// <param name="CancelUrl">Where the provider sends a buyer who backs out, on providers that offer it.</param>
/// <param name="DiscountId">
/// The provider's id for a discount to apply: Paddle's <c>dsc_…</c>, or a Stripe coupon. Typically the one an earlier
/// purchase had (<see cref="Purchased.DiscountId"/>), to sell the same price again at the same terms. The provider
/// refuses a discount that is archived (Paddle), deleted (Stripe), expired or used up, and the call then throws. Not
/// signed: a discount only lowers what the buyer pays, and <see cref="Purchased.DiscountId"/> says which one the
/// payment had.
/// </param>
public sealed record CheckoutRequest(
    string PriceId,
    string Subject,
    string Item,
    IReadOnlyDictionary<string, string>? AppData = null,
    Uri? ReturnUrl = null,
    Uri? CancelUrl = null,
    string? DiscountId = null);
