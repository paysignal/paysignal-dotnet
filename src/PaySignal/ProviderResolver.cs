using Microsoft.Extensions.Options;

namespace PaySignal;

/// <summary>Finds the registered provider a call or a webhook is for.</summary>
internal sealed class ProviderResolver(IEnumerable<IPaymentProvider> providers, IOptions<PaySignalOptions> options)
{
    private readonly IReadOnlyList<IPaymentProvider> _providers = providers.ToList();

    /// <summary>The provider with this name, or null if none is registered under it.</summary>
    public IPaymentProvider? Find(string name) =>
        _providers.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The provider for a call: the one named, else the configured default, else the only one
    /// registered.
    /// </summary>
    /// <exception cref="PaySignalException">
    /// The name matches no provider, or no name was given and there is not exactly one to fall back on.
    /// </exception>
    public IPaymentProvider Resolve(string? name)
    {
        var requested = string.IsNullOrWhiteSpace(name) ? options.Value.Provider : name;
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return Find(requested)
                ?? throw new PaySignalException($"No payment provider named '{requested}' is registered.");
        }

        return _providers.Count switch
        {
            1 => _providers[0],
            0 => throw new PaySignalException(
                "No payment provider is registered. Add one, for example AddPaddle()."),
            _ => throw new PaySignalException(
                "Several payment providers are registered. Name one in the call, or set PaySignal:Provider."),
        };
    }
}
