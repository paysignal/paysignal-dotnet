using FluentAssertions;
using PaySignal.Log;
using PaySignal.Pulse;

namespace PaySignal.Tests.Pulse;

public class PulseCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 28, 15, 0, 0, TimeSpan.Zero);

    private static WebhookLogEntry Entry(
        DateTimeOffset receivedAt, DeliveryOutcome outcome = DeliveryOutcome.Accepted, string? signal = null, DateTimeOffset? occurredAt = null,
        string? eventId = null) =>
        new(Guid.NewGuid().ToString("N"), "paddle", receivedAt, outcome)
        {
            Signal = signal,
            OccurredAt = occurredAt,
            EventId = occurredAt is null ? null : eventId ?? $"evt_{Guid.NewGuid():N}",
        };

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
    public void lag_is_drawn_only_from_entries_that_carry_an_occurred_at()
    {
        var entries = new[]
        {
            Entry(Now, occurredAt: Now.AddSeconds(-10)),
            Entry(Now, occurredAt: Now.AddSeconds(-30)),
            Entry(Now), // no occurred_at: not a rejection or unknown-provider entry, just not counted
        };

        var lag = PulseCalculator.Compute(entries, Now, null, false).Lag;

        lag!.Count.Should().Be(2);
        lag.MedianSeconds.Should().Be(20);
    }

    [Fact]
    public void a_retried_delivery_counts_its_first_attempt_only()
    {
        var occurredAt = Now.AddHours(-6);
        var entries = new[]
        {
            Entry(occurredAt.AddSeconds(4), DeliveryOutcome.HandlerFailed, occurredAt: occurredAt, eventId: "evt_retried"),
            Entry(occurredAt.AddHours(5), occurredAt: occurredAt, eventId: "evt_retried"), // Paddle's retry, hours on
            Entry(Now.AddMinutes(-30), occurredAt: occurredAt, eventId: "evt_retried"),   // replayed from the dashboard
        };

        var lag = PulseCalculator.Compute(entries, Now, null, false).Lag;

        lag!.Count.Should().Be(1);
        lag.MedianSeconds.Should().Be(4);
        lag.P95Seconds.Should().Be(4);
    }

    [Fact]
    public void the_same_event_id_from_two_providers_is_two_events()
    {
        var entries = new[]
        {
            Entry(Now, occurredAt: Now.AddSeconds(-2), eventId: "evt_1"),
            Entry(Now, occurredAt: Now.AddSeconds(-6), eventId: "evt_1") with { Provider = "stripe" },
        };

        PulseCalculator.Compute(entries, Now, null, false).Lag!.Count.Should().Be(2);
    }

    [Fact]
    public void one_slow_event_moves_the_95th_percentile_not_the_median()
    {
        // 19 events in 2 seconds and one in an hour.
        var entries = Enumerable.Range(0, 19).Select(_ => Entry(Now, occurredAt: Now.AddSeconds(-2)))
            .Append(Entry(Now, occurredAt: Now.AddHours(-1)))
            .ToArray();

        var lag = PulseCalculator.Compute(entries, Now, null, false).Lag;

        lag!.MedianSeconds.Should().Be(2);
        lag.P95Seconds.Should().BeGreaterThan(2).And.BeLessThan(3600);
    }

    [Theory]
    [InlineData(new double[] { 5 }, 0.5, 5)]
    [InlineData(new double[] { 1, 3 }, 0.5, 2)]
    [InlineData(new double[] { 1, 2, 3, 4, 5 }, 0.5, 3)]
    [InlineData(new double[] { 1, 2, 3, 4, 5 }, 0.95, 4.8)]
    [InlineData(new double[] { 1, 2, 3, 4, 5 }, 1, 5)]
    public void a_percentile_interpolates_between_neighbours(double[] sorted, double fraction, double expected)
    {
        PulseCalculator.Percentile(sorted, fraction).Should().BeApproximately(expected, 1e-9);
    }

    [Fact]
    public void a_delivery_that_arrived_before_it_happened_by_the_clocks_is_not_counted_as_lag()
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
