using FluentAssertions;
using PaySignal.Log;

namespace PaySignal.Tests.Log;

public class InMemoryWebhookLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 28, 12, 0, 0, TimeSpan.Zero);

    private static WebhookLogEntry Entry(string id, DateTimeOffset receivedAt) =>
        new(id, "paddle", receivedAt, DeliveryOutcome.Accepted);

    [Fact]
    public async Task entries_list_newest_first_a_page_at_a_time()
    {
        var log = new InMemoryWebhookLog();
        for (var i = 0; i < 30; i++)
            await log.WriteAsync(Entry($"e{i:D2}", Now.AddMinutes(-i)));

        var first = await log.ListAsync(DeliveryFilter.All, null, 25);
        var second = await log.ListAsync(DeliveryFilter.All, first.NextCursor, 25);

        first.Entries.Select(e => e.Id).Should().Equal(Enumerable.Range(0, 25).Select(i => $"e{i:D2}"));
        second.Entries.Select(e => e.Id).Should().Equal(Enumerable.Range(25, 5).Select(i => $"e{i:D2}"));
        second.NextCursor.Should().BeNull();
    }

    [Fact]
    public async Task a_full_last_page_offers_no_empty_page_after_it()
    {
        var log = new InMemoryWebhookLog();
        for (var i = 0; i < 25; i++)
            await log.WriteAsync(Entry($"e{i:D2}", Now.AddMinutes(-i)));

        (await log.ListAsync(DeliveryFilter.All, null, 25)).NextCursor.Should().BeNull();
    }

    [Fact]
    public async Task deliveries_in_the_same_instant_are_neither_lost_nor_repeated_across_pages()
    {
        var log = new InMemoryWebhookLog();
        foreach (var id in new[] { "a", "b", "c" })
            await log.WriteAsync(Entry(id, Now));

        var first = await log.ListAsync(DeliveryFilter.All, null, 2);
        var second = await log.ListAsync(DeliveryFilter.All, first.NextCursor, 2);

        first.Entries.Concat(second.Entries).Select(e => e.Id).Should().BeEquivalentTo(["a", "b", "c"]);
    }

    [Fact]
    public async Task a_filter_narrows_the_listing()
    {
        var log = new InMemoryWebhookLog();
        await log.WriteAsync(Entry("match", Now) with { Refs = new PaymentRefs(SubscriptionId: "sub_1") });
        await log.WriteAsync(Entry("other", Now.AddMinutes(-1)) with { Refs = new PaymentRefs(SubscriptionId: "sub_2") });

        var page = await log.ListAsync(DeliveryFilter.BySubscription("paddle", "sub_1"), null, 25);

        page.Entries.Select(e => e.Id).Should().Equal("match");
    }

    [Fact]
    public async Task only_the_newest_entries_are_kept_past_the_capacity()
    {
        var log = new InMemoryWebhookLog();
        for (var i = 0; i <= InMemoryWebhookLog.Capacity; i++)
            await log.WriteAsync(Entry($"e{i:D5}", Now.AddSeconds(i)));

        var cursor = (string?)null;
        var ids = new List<string>();
        do
        {
            var page = await log.ListAsync(DeliveryFilter.All, cursor, 1_000);
            ids.AddRange(page.Entries.Select(e => e.Id));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        ids.Should().HaveCount(InMemoryWebhookLog.Capacity).And.NotContain("e00000");
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("yesterday#e1")]
    public async Task a_cursor_it_did_not_hand_out_is_refused(string cursor)
    {
        var act = () => new InMemoryWebhookLog().ListAsync(DeliveryFilter.All, cursor, 25);

        await act.Should().ThrowAsync<FormatException>();
    }
}
