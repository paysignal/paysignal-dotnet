using FluentAssertions;
using PaySignal.Log;

namespace PaySignal.Tests.Log;

/// <summary>
/// <see cref="LogWindow"/> pages a reader back to a cutoff. A fake reader stands in so the cap and the
/// cutoff can be exercised without writing thousands of real entries.
/// </summary>
public class LogWindowTests
{
    private static WebhookLogEntry EntryAt(DateTimeOffset receivedAt) =>
        new(Guid.NewGuid().ToString("N"), "paddle", receivedAt, DeliveryOutcome.Accepted);

    [Fact]
    public async Task stops_at_the_first_entry_older_than_the_cutoff()
    {
        var now = DateTimeOffset.UtcNow;
        var reader = new PagedFakeReader(
        [
            [EntryAt(now), EntryAt(now.AddDays(-1)), EntryAt(now.AddDays(-10))],
        ]);

        var (entries, newest, truncated) = await LogWindow.ReadAsync(reader, DeliveryFilter.All, now.AddDays(-5));

        entries.Should().HaveCount(2);
        newest!.ReceivedAt.Should().Be(now);
        truncated.Should().BeFalse();
    }

    [Fact]
    public async Task the_newest_entry_is_reported_even_when_it_predates_the_cutoff()
    {
        var now = DateTimeOffset.UtcNow;
        var reader = new PagedFakeReader([[EntryAt(now.AddDays(-30))]]);

        var (entries, newest, truncated) = await LogWindow.ReadAsync(reader, DeliveryFilter.All, now.AddDays(-5));

        entries.Should().BeEmpty();
        newest!.ReceivedAt.Should().Be(now.AddDays(-30));
        truncated.Should().BeFalse();
    }

    [Fact]
    public async Task an_empty_log_reports_no_newest_entry_and_is_not_truncated()
    {
        var reader = new PagedFakeReader([[]]);

        var (entries, newest, truncated) = await LogWindow.ReadAsync(reader, DeliveryFilter.All, DateTimeOffset.UtcNow.AddDays(-5));

        entries.Should().BeEmpty();
        newest.Should().BeNull();
        truncated.Should().BeFalse();
    }

    [Fact]
    public async Task reaching_the_last_page_with_nothing_left_stops_without_being_truncated()
    {
        var now = DateTimeOffset.UtcNow;
        var reader = new PagedFakeReader(
        [
            [EntryAt(now)],
            [EntryAt(now.AddDays(-1))],
        ]);

        var (entries, _, truncated) = await LogWindow.ReadAsync(reader, DeliveryFilter.All, now.AddDays(-30));

        entries.Should().HaveCount(2);
        truncated.Should().BeFalse();
    }

    [Fact]
    public async Task a_window_that_never_reaches_the_cutoff_or_the_end_is_truncated()
    {
        var now = DateTimeOffset.UtcNow;
        // 21 pages that never dip below the cutoff and never run out: past LogWindow's 20-page cap.
        var pages = Enumerable.Range(0, 21).Select(_ => new[] { EntryAt(now) }).ToArray();
        var reader = new PagedFakeReader(pages);

        var (entries, _, truncated) = await LogWindow.ReadAsync(reader, DeliveryFilter.All, now.AddDays(-30));

        entries.Should().HaveCount(20); // one entry per page, capped at 20 pages
        truncated.Should().BeTrue();
    }

    [Fact]
    public async Task every_page_is_read_through_the_filter_it_was_given()
    {
        var now = DateTimeOffset.UtcNow;
        var reader = new PagedFakeReader([[EntryAt(now)], [EntryAt(now.AddMinutes(-1))]]);

        await LogWindow.ReadAsync(reader, DeliveryFilter.ByProvider("paddle"), now.AddDays(-1));

        reader.Filters.Should().HaveCount(2).And.OnlyContain(filter => filter == DeliveryFilter.ByProvider("paddle"));
    }

    /// <summary>Hands out fixed pages in order, whatever the filter, and keeps the filters it was asked for.</summary>
    private sealed class PagedFakeReader(IReadOnlyList<IReadOnlyList<WebhookLogEntry>> pages) : IWebhookLogReader
    {
        private int _next;

        public List<DeliveryFilter> Filters { get; } = [];

        public Task<DeliveryPage> ListAsync(DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default)
        {
            Filters.Add(filter);
            var index = _next;
            var page = index < pages.Count ? pages[index] : [];
            _next++;

            var hasNext = _next < pages.Count;
            return Task.FromResult(new DeliveryPage(page, hasNext ? _next.ToString() : null));
        }
    }
}
