namespace PaySignal.Setup;

/// <summary>
/// Implemented by a provider that can check its own settings against its account at the provider: the
/// webhook destinations there, the events they send, the secret they sign with. The admin area's Setup
/// page runs every one registered. A check reads only; it changes nothing at the provider.
/// </summary>
public interface IProviderSetupCheck
{
    /// <summary>The provider's name, as <see cref="IPaymentProvider.Name"/> gives it.</summary>
    string Provider { get; }

    /// <summary>
    /// Checks the settings. Every way the check can fail — no key, a refused call, the provider down — is a
    /// finding in the report, not an exception, so the page always has something to show.
    /// </summary>
    /// <param name="context">Where this app expects the provider to deliver.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    Task<SetupReport> CheckAsync(SetupCheckContext context, CancellationToken cancellationToken = default);
}
