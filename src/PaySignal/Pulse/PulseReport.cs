namespace PaySignal.Pulse;

/// <summary>What the Pulse page shows: counts, not money — Paddle's own dashboard already covers revenue.</summary>
/// <param name="LastDeliveryAt">When the most recent delivery of any kind arrived. Null when the log is empty.</param>
/// <param name="WindowDays">How many days <see cref="Days"/> covers.</param>
/// <param name="Days">One entry per day of the window, oldest first, every day present even when it had no deliveries.</param>
/// <param name="Lag">Arrival lag over the window, or null when nothing in it carries an <c>occurred_at</c>.</param>
/// <param name="Truncated">
/// True when the window held more than Pulse reads in one pass, so the counts are a lower bound, not exact.
/// A quiet log never reaches this; a very busy one is shown honestly rather than silently undercounted.
/// </param>
internal sealed record PulseReport(
    DateTimeOffset? LastDeliveryAt,
    int WindowDays,
    IReadOnlyList<PulseDay> Days,
    PulseLag? Lag,
    bool Truncated);
