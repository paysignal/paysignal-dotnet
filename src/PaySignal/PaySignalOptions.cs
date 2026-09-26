namespace PaySignal;

/// <summary>Settings that apply across providers, read from the <c>PaySignal</c> section.</summary>
public sealed class PaySignalOptions
{
    /// <summary>The configuration section these settings are read from.</summary>
    public const string SectionName = "PaySignal";

    /// <summary>
    /// The provider <see cref="IPaySignal"/> uses when a call names none. Needed only once more
    /// than one provider is registered.
    /// </summary>
    public string? Provider { get; set; }
}
