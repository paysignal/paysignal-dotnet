namespace PaySignal.Setup;

/// <summary>A webhook destination at the provider that points at this app's webhook path, and what was found about it.</summary>
/// <param name="Id">The provider's id for it.</param>
/// <param name="Name">The name it was given at the provider.</param>
/// <param name="Url">Where it delivers.</param>
/// <param name="UsesThisSecret">
/// True when it signs with the secret this app verifies with: the destination this app's deliveries come
/// from. The secret itself is compared, never returned.
/// </param>
/// <param name="AtThisHost">True when its host is the one the admin page was opened at.</param>
/// <param name="Findings">What was found about it.</param>
public sealed record SetupDestination(
    string Id,
    string Name,
    string Url,
    bool UsesThisSecret,
    bool AtThisHost,
    IReadOnlyList<SetupFinding> Findings);
