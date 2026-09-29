namespace PaySignal.Pulse;

/// <summary>
/// How long a delivery took to arrive after the provider says it happened, over the deliveries in the
/// window that carry an <c>occurred_at</c> (a rejected or unknown-provider entry does not). A delivery
/// that arrived before its own <c>occurred_at</c>, by the clocks, is left out: it is clock skew, not lag,
/// and would pull the average the wrong way.
/// </summary>
/// <param name="Count">How many deliveries the average and max are drawn from.</param>
/// <param name="AverageSeconds">The mean lag.</param>
/// <param name="MaxSeconds">The longest lag.</param>
internal sealed record PulseLag(int Count, double AverageSeconds, double MaxSeconds);
