namespace PaySignal.Pulse;

/// <summary>
/// How long an event took to arrive after the provider says it happened, over the events in the window that
/// carry an <c>occurred_at</c> (a rejected or unknown-provider entry does not), each by its first attempt in
/// the window only.
/// A median and a 95th percentile rather than a mean and a maximum, so one slow outlier does not set the
/// figure. A delivery that arrived before its own <c>occurred_at</c>, by the clocks, is left out: it is clock
/// skew, not lag.
/// </summary>
/// <param name="Count">How many events the figures are drawn from.</param>
/// <param name="MedianSeconds">Half the events arrived within this.</param>
/// <param name="P95Seconds">95 in 100 of the events arrived within this.</param>
internal sealed record PulseLag(int Count, double MedianSeconds, double P95Seconds);
