using PaySignal.Setup;

namespace PaySignal.Reconciliation;

/// <summary>
/// What a provider's reconciliation check found: its own events against what it says it sent this app's
/// destination, against what actually arrived in the log.
/// </summary>
/// <param name="Provider">The provider's name.</param>
/// <param name="WindowStart">The start of the period checked.</param>
/// <param name="WindowEnd">The end of the period checked, usually now.</param>
/// <param name="Findings">
/// Settings-shaped findings, reusing <see cref="SetupFinding"/>: which destination the check used, or why
/// it could not run at all — no key, no matching destination, the provider unreachable. Empty
/// <see cref="Flags"/> with no problem finding here means the window was checked and nothing was flagged.
/// </param>
/// <param name="Flags">The mismatches found, newest first. Empty when the check could not run.</param>
public sealed record ReconciliationReport(
    string Provider,
    DateTimeOffset WindowStart,
    DateTimeOffset WindowEnd,
    IReadOnlyList<SetupFinding> Findings,
    IReadOnlyList<ReconciliationFlag> Flags);
