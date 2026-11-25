namespace PaySignal.Stripe;

/// <summary>Settings for the Stripe provider.</summary>
public sealed class StripeOptions
{
    /// <summary>The configuration section the settings are read from unless <c>AddStripe</c> is given another.</summary>
    public const string SectionName = "PaySignal:Stripe";

    /// <summary>
    /// Stripe's secret key: <c>sk_test_…</c> or <c>sk_live_…</c>, or a restricted key (<c>rk_…</c>) with the
    /// permissions the docs' Stripe setup page lists. Whether it is a test or a live key picks the mode: Stripe has one
    /// API host for both. A secret; it never reaches the browser.
    /// </summary>
    public string? SecretKey { get; set; }

    /// <summary>
    /// The webhook endpoint's signing secret, <c>whsec_…</c>. Webhooks are rejected while it is empty. A test-mode and
    /// a live endpoint have different ones.
    /// </summary>
    public string? WebhookSecret { get; set; }

    /// <summary>
    /// The secret each checkout's own data is signed with. <c>CreateCheckoutAsync</c> stamps a signature of the
    /// subject, the item, the app data and the price into the Checkout Session's <c>metadata</c>, and a completed
    /// session raises <see cref="Purchased"/> only when that signature verifies. While it is empty no checkout can
    /// start and no purchase is raised. A long random value of its own, kept on the server: not derived from
    /// <see cref="SecretKey"/>, since Stripe retries a webhook for days and a key rolled meanwhile would drop a paid
    /// purchase. Changing it drops the purchase of any checkout opened before and paid after.
    /// </summary>
    public string? CheckoutSigningKey { get; set; }

    /// <summary>
    /// How far a webhook's signed timestamp may sit from now, in seconds. Stripe's own libraries allow five minutes.
    /// </summary>
    public int WebhookToleranceSeconds { get; set; } = 300;
}
