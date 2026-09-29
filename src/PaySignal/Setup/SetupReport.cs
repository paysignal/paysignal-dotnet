namespace PaySignal.Setup;

/// <summary>What a provider's setup check found.</summary>
/// <param name="Provider">The provider's name.</param>
/// <param name="Settings">This app's own settings for the provider, and whether its account could be read.</param>
/// <param name="Destinations">
/// The provider's webhook destinations that point at this app's webhook path, the one this app's secret
/// belongs to first. Empty when none does, or the account could not be read.
/// </param>
public sealed record SetupReport(
    string Provider,
    IReadOnlyList<SetupFinding> Settings,
    IReadOnlyList<SetupDestination> Destinations);
