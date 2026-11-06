namespace PaySignal.Pulse;

/// <summary>One day's deliveries, oldest day of the window first.</summary>
/// <param name="Date">The day, midnight to midnight UTC, whatever the zone of the person reading it.</param>
/// <param name="Total">How many deliveries arrived.</param>
/// <param name="ByOutcome">Counts keyed the same way the Deliveries page's outcome is spelled, such as <c>handler-failed</c>.</param>
/// <param name="BySignal">Counts keyed by the signal's type name, such as <c>Purchased</c>. Deliveries that raised none are not counted here.</param>
internal sealed record PulseDay(
    DateOnly Date,
    int Total,
    IReadOnlyDictionary<string, int> ByOutcome,
    IReadOnlyDictionary<string, int> BySignal);
