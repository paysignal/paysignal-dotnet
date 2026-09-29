using PaySignal.Log;
using PaySignal.Setup;

namespace PaySignal.Reconciliation;

/// <summary>
/// Implemented by a provider that can reconcile its own account against this app's delivery log: its
/// events, what it says it sent this app's destination, and what actually arrived. The admin area's
/// Reconciliation page runs every one registered. A check reads only; it changes nothing at the provider
/// or in the log.
/// </summary>
public interface IProviderReconciliationCheck
{
    /// <summary>The provider's name, as <see cref="IPaymentProvider.Name"/> gives it.</summary>
    string Provider { get; }

    /// <summary>
    /// Checks the window. Every way the check can fail — no key, a refused call, the provider down, no
    /// destination this app's secret matches — is a finding in the report, not an exception.
    /// </summary>
    /// <param name="context">Where this app expects the provider to deliver.</param>
    /// <param name="log">The delivery log, to compare against.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    Task<ReconciliationReport> CheckAsync(
        SetupCheckContext context, IWebhookLogReader log, CancellationToken cancellationToken = default);
}
