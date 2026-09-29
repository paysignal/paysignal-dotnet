namespace PaySignal.Setup;

/// <summary>One thing a setup check looked at, and how it came out.</summary>
/// <param name="Title">What was checked, in a few words, such as <c>Events</c>.</param>
/// <param name="Status">How it came out.</param>
/// <param name="Detail">
/// What was found, and for a problem, what to do about it. Never a secret or any part of one.
/// </param>
public sealed record SetupFinding(string Title, SetupStatus Status, string Detail)
{
    /// <summary>A list the detail refers to, such as the events a destination is missing.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];
}
