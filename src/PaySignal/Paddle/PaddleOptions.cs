namespace PaySignal.Paddle;

/// <summary>Settings for the Paddle provider.</summary>
public sealed class PaddleOptions
{
    /// <summary>The configuration section the settings are read from unless <c>AddPaddle</c> is given another.</summary>
    public const string SectionName = "PaySignal:Paddle";

    /// <summary>Paddle's live API, and the default.</summary>
    public const string DefaultApiUrl = "https://api.paddle.com";

    /// <summary>
    /// Which Paddle environment to call: <see cref="DefaultApiUrl"/> for live, or
    /// <c>https://sandbox-api.paddle.com</c>. The checkout page's sandbox setting must match, since
    /// a live transaction cannot be opened by a sandbox page and fails at payment time.
    /// </summary>
    public string ApiUrl { get; set; } = DefaultApiUrl;

    /// <summary>Paddle's server API key. A secret; it never reaches the browser.</summary>
    public string? ApiKey { get; set; }

    /// <summary>The notification destination's secret. Webhooks are rejected while it is empty.</summary>
    public string? WebhookSecret { get; set; }

    /// <summary>
    /// The secret each checkout's own data is signed with. <c>CreateCheckoutAsync</c> stamps a signature of the
    /// subject, the item, the app data and the price into the transaction's <c>custom_data</c>, and a completed
    /// transaction raises <see cref="Purchased"/> only when that signature verifies. While it is empty no checkout
    /// can start and no purchase is raised. A long random value of its own, kept on the server: not derived from
    /// <see cref="ApiKey"/>, since Paddle redelivers a webhook for days and a key rotated meanwhile would drop a
    /// paid purchase. Changing it drops the purchase of any checkout opened before and paid after.
    /// </summary>
    public string? CheckoutSigningKey { get; set; }

    /// <summary>How far a webhook's signed timestamp may sit from now, in seconds.</summary>
    public int WebhookToleranceSeconds { get; set; } = 5;

    /// <summary>
    /// Sent as each transaction's <c>checkout.url</c>, so the buyer lands on that page — for example
    /// <c>https://checkout.example.com</c>. Unset, Paddle uses the account's default payment link.
    /// </summary>
    public string? CheckoutUrl { get; set; }
}
