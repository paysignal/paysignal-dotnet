namespace PaySignal;

/// <summary>Settings that apply across providers, read from the <c>PaySignal</c> section.</summary>
public sealed class PaySignalOptions
{
    /// <summary>The configuration section these settings are read from.</summary>
    public const string SectionName = "PaySignal";

    /// <summary>The default for <see cref="MaxWebhookBodyBytes"/>: 256 KB.</summary>
    public const int DefaultMaxWebhookBodyBytes = 256 * 1024;

    /// <summary>
    /// The provider <see cref="IPaySignal"/> uses when a call names none. Needed only once more
    /// than one provider is registered.
    /// </summary>
    public string? Provider { get; set; }

    /// <summary>
    /// The largest webhook body the route reads, in bytes. A larger one is answered 413 and never verified:
    /// reading stops as soon as it passes the limit, or never starts when its <c>Content-Length</c> is already
    /// over it. The route is anonymous, so without a limit anyone could have it read any size before the
    /// signature shows they are not the provider. A provider's event is a few KB.
    /// </summary>
    public int MaxWebhookBodyBytes { get; set; } = DefaultMaxWebhookBodyBytes;
}
