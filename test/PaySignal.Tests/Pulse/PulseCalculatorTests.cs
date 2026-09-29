using FluentAssertions;
using PaySignal.Log;
using PaySignal.Pulse;

namespace PaySignal.Tests.Pulse;

public class PulseCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 28, 15, 0, 0, TimeSpan.Zero);

    private static WebhookLogEntry Entry(
        DateTimeOffset receivedAt, DeliveryOutcome outcome = DeliveryOutcome.Accepted, string? signal = null, DateTimeOffset? occurredAt = null) =>
        new(Guid.NewGuid().ToString("N"), "paddle", receivedAt, outcome) { Signal = signal, OccurredAt = occurredAt };

    [Fact]
    public void the_window_covers_fourteen_days_ending_today_oldest_first()
    {
        var report = PulseCalculator.Compute([], Now, null, false);

        report.Days.Should().HaveCount(14);
        report.Days[0].Date.Should().Be(new DateOnly(2026, 9, 15));
        report.Days[^1].Date.Should().Be(new DateOnly(2026, 9, 28));
    }

    [Fact]
    public void every_day_is_present_even_with_nothing_in_it()
    {
        var report = PulseCalculator.Compute([], Now, null, false);

        report.Days.Should().OnlyContain(d => d.Total == 0);
    }

    [Fact]
    public void entries_are_bucketed_by_their_received_day_in_utc()
    {
        var entries = new[]
        {
            Entry(new DateTimeOffset(2026, 9, 28, 1, 0, 0, TimeSpan.Zero)),
            Entry(new DateTimeOffset(2026, 9, 27, 23, 59, 0, TimeSpan.Zero)),
        };

        var report = PulseCalculator.Compute(entries, Now, null, false);

        report.Days.Single(d => d.Date == new DateOnly(2026, 9, 28)).Total.Should().Be(1);
        report.Days.Single(d => d.Date == new DateOnly(2026, 9, 27)).Total.Should().Be(1);
    }

    [Fact]
    public void outcomes_are_counted_by_the_same_spelling_the_deliveries_page_uses()
    {
        var entries = new[]
        {
            Entry(Now, DeliveryOutcome.Accepted),
            Entry(Now, DeliveryOutcome.HandlerFailed),
            Entry(Now, DeliveryOutcome.UnknownProvider),
        };

        var day = PulseCalculator.Compute(entries, Now, null, false).Days.Single(d => d.Date == DateOnly.FromDateTime(Now.UtcDateTime));

        day.ByOutcome.Should().Equal(new Dictionary<string, int>
        {
            ["accepted"] = 1,
            ["handler-failed"] = 1,
            ["unknown-provider"] = 1,
        });
    }

    [Fact]
    public void signals_are_counted_and_a_delivery_with_none_is_left_out()
    {
        var entries = new[]
        {
            Entry(Now, signal: "Purchased"),
            Entry(Now, signal: "Purchased"),
            Entry(Now, signal: "Renewed"),
            Entry(Now), // no signal
        };

        var day = PulseCalculator.Compute(entries, Now, null, false).Days.Single(d => d.Date == DateOnly.FromDateTime(Now.UtcDateTime));

        day.BySignal.Should().Equal(new Dictionary<string, int> { ["Purchased"] = 2, ["Renewed"] = 1 });
    }

    [Fact]
    public void lag_averages_only_entries_that_carry_an_occurred_at()
    {
        var entries = new[]
        {
            Entry(Now, occurredAt: Now.AddSeconds(-10)),
            Entry(Now, occurredAt: Now.AddSeconds(-30)),
            Entry(Now), // no occurred_at: not a rejection or unknown-provider entry, just not counted
        };

        var lag = PulseCalculator.Compute(entries, Now, null, false).Lag;

        lag!.Count.Should().Be(2);
        lag.AverageSeconds.Should().Be(20);
        lag.MaxSeconds.Should().Be(30);
    }

    [Fact]
    public void a_delivery_that_arrived_before_it_happened_by_the_clocks_does_not_pull_the_average_negative()
    {
        var entries = new[] { Entry(Now, occurredAt: Now.AddSeconds(10)) }; // occurred "after" it arrived: skew

        PulseCalculator.Compute(entries, Now, null, false).Lag.Should().BeNull();
    }

    [Fact]
    public void with_nothing_carrying_a_lag_there_is_no_lag_summary()
    {
        PulseCalculator.Compute([], Now, null, false).Lag.Should().BeNull();
    }

    [Fact]
    public void the_last_delivery_time_and_the_truncated_flag_pass_through_unchanged()
    {
        var lastDeliveryAt = Now.AddDays(-40);

        var report = PulseCalculator.Compute([], Now, lastDeliveryAt, truncated: true);

        report.LastDeliveryAt.Should().Be(lastDeliveryAt);
        report.Truncated.Should().BeTrue();
    }
}
