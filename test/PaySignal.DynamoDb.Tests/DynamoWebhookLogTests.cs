using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PaySignal.AspNetCore;
using PaySignal.DynamoDb.Tests.TestSupport;
using PaySignal.Log;

namespace PaySignal.DynamoDb.Tests;

/// <summary>Against DynamoDB Local, each test in a table of its own that is dropped afterwards.</summary>
public sealed class DynamoWebhookLogTests : IAsyncLifetime
{
    // Far ahead of the real clock on purpose. DynamoDB Local deletes items whose expiresAt the real clock has
    // passed, in a sweep a few seconds after they are written, so an entry dated a retention behind it could
    // vanish between a test's write and its read.
    private static readonly DateTimeOffset Now = new(2100, 9, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly IAmazonDynamoDB _client = LocalDynamo.Client();
    private readonly string _table = LocalDynamo.NewTableName();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        try
        {
            await _client.DeleteTableAsync(_table);
        }
        catch (ResourceNotFoundException)
        {
            // The test never got as far as creating it.
        }

        _client.Dispose();
    }

    private DynamoWebhookLog Log(Action<DynamoLogOptions>? configure = null, DateTimeOffset? now = null, ILogger? logger = null)
    {
        var options = new DynamoLogOptions { CreateTableIfMissing = true };
        configure?.Invoke(options);
        return new DynamoWebhookLog(() => _client, _table, options, new FixedTime(now ?? Now), logger ?? NullLogger.Instance);
    }

    private static WebhookLogEntry Entry(string id, DateTimeOffset receivedAt, PaymentRefs? refs = null, params DeliveryLink[] links) =>
        new(id, "paddle", receivedAt, DeliveryOutcome.Accepted)
        {
            EventId = $"evt_{id}",
            EventType = "transaction.completed",
            Signal = "Purchased",
            Refs = refs,
            Links = links,
        };

    private static async Task WriteAllAsync(IWebhookLog log, IEnumerable<WebhookLogEntry> entries)
    {
        foreach (var entry in entries)
            await log.WriteAsync(entry);
    }

    // ── Round trip ───────────────────────────────────────────────────────────────────────────────────

    [DynamoFact]
    public async Task an_entry_reads_back_as_it_was_written()
    {
        var log = Log();
        var entry = new WebhookLogEntry("e1", "paddle", Now.AddMinutes(-5), DeliveryOutcome.HandlerFailed)
        {
            EventId = "evt_1",
            EventType = "transaction.completed",
            OccurredAt = Now.AddMinutes(-6),
            Signal = "Purchased",
            Refs = new PaymentRefs("txn_1", "sub_1", "ctm_1"),
            Detail = null,
            Handlers = [new HandlerOutcome("GrantLicense", true), new HandlerOutcome("SendReceipt", false, "TimeoutException")],
            Links = [new DeliveryLink("license", "L-ABC123")],
        };

        await log.WriteAsync(entry);
        var page = await log.ListAsync(DeliveryFilter.All, cursor: null, pageSize: 25);

        page.Entries.Should().ContainSingle().Which.Should().BeEquivalentTo(entry);
    }

    [DynamoFact]
    public async Task a_rejected_entry_keeps_its_reason()
    {
        var log = Log();
        var entry = new WebhookLogEntry("r1", "paddle", Now, DeliveryOutcome.Rejected)
        {
            Rejection = WebhookRejection.Stale,
            Detail = "signature timestamp was outside the 5s tolerance",
        };

        await log.WriteAsync(entry);

        (await log.ListAsync(DeliveryFilter.All, null, 25)).Entries.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(entry);
    }

    [DynamoFact]
    public async Task each_item_expires_the_retention_after_the_delivery_arrived()
    {
        var log = Log(options => options.Retention = TimeSpan.FromDays(30));
        await log.WriteAsync(Entry("e1", Now));

        var items = await _client.ScanAsync(new ScanRequest { TableName = _table });

        items.Items.Should().NotBeEmpty().And.OnlyContain(item =>
            item["expiresAt"].N == Now.AddDays(30).ToUnixTimeSeconds().ToString());
    }

    [DynamoTheory]
    [InlineData("""{"id":"bad","provider":"paddle","receivedAt":"2100-09-28T12:00:00+00:00","outcome":"refunded-twice"}""")]
    [InlineData("not json")]
    [InlineData(null)]
    public async Task an_item_no_entry_can_be_read_from_is_skipped_with_a_warning(string? body)
    {
        var logger = new WarningsLogger();
        var log = Log(logger: logger);
        await log.WriteAsync(Entry("good", Now.AddMinutes(-1)));

        // Newer than the good entry, in the same month's key, as a newer version or a hand edit would leave it.
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "all#2100-09" },
            ["sk"] = new() { S = "2100-09-28T12:00:00.0000000Z#bad" },
        };
        if (body is not null)
            item["entry"] = new AttributeValue { S = body };
        await _client.PutItemAsync(_table, item);

        var page = await log.ListAsync(DeliveryFilter.All, null, 25);

        page.Entries.Select(e => e.Id).Should().Equal("good");
        logger.Warnings.Should().ContainSingle().Which.Should().Contain("all#2100-09").And.Contain("#bad");
    }

    // ── Paging ───────────────────────────────────────────────────────────────────────────────────────

    [DynamoFact]
    public async Task every_delivery_lists_newest_first_a_page_at_a_time()
    {
        var log = Log();
        await WriteAllAsync(log, Enumerable.Range(0, 30).Select(i => Entry($"e{i:D2}", Now.AddMinutes(-i))));

        var first = await log.ListAsync(DeliveryFilter.All, null, 25);
        var second = await log.ListAsync(DeliveryFilter.All, first.NextCursor, 25);

        first.Entries.Select(e => e.Id).Should().Equal(Enumerable.Range(0, 25).Select(i => $"e{i:D2}"));
        second.Entries.Select(e => e.Id).Should().Equal(Enumerable.Range(25, 5).Select(i => $"e{i:D2}"));
        second.NextCursor.Should().BeNull();
    }

    [DynamoFact]
    public async Task a_page_that_skips_an_unreadable_item_reads_on_from_where_dynamodb_stopped()
    {
        var log = Log();
        await WriteAllAsync(log, Enumerable.Range(0, 3).Select(i => Entry($"e{i}", Now.AddMinutes(-1 - i))));

        // Newest in the month's key, so the first query's two items hold one entry, and the page reads on
        // from the last key DynamoDB evaluated.
        await _client.PutItemAsync(_table, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "all#2100-09" },
            ["sk"] = new() { S = "2100-09-28T12:00:00.0000000Z#bad" },
        });

        var ids = new List<string>();
        var page = await log.ListAsync(DeliveryFilter.All, null, 1);
        ids.AddRange(page.Entries.Select(e => e.Id));
        while (page.NextCursor is { } cursor)
        {
            page = await log.ListAsync(DeliveryFilter.All, cursor, 1);
            ids.AddRange(page.Entries.Select(e => e.Id));
        }

        ids.Should().Equal("e0", "e1", "e2");
    }

    [DynamoFact]
    public async Task a_full_last_page_offers_no_empty_page_after_it()
    {
        var log = Log();
        await WriteAllAsync(log, Enumerable.Range(0, 25).Select(i => Entry($"e{i:D2}", Now.AddMinutes(-i))));

        var page = await log.ListAsync(DeliveryFilter.All, null, 25);

        page.Entries.Should().HaveCount(25);
        page.NextCursor.Should().BeNull();
    }

    [DynamoFact]
    public async Task a_page_reaches_back_across_months_that_have_no_deliveries()
    {
        var log = Log();
        await log.WriteAsync(Entry("september", Now));
        await log.WriteAsync(Entry("july", new DateTimeOffset(2100, 7, 3, 9, 0, 0, TimeSpan.Zero)));

        var page = await log.ListAsync(DeliveryFilter.All, null, 25);

        page.Entries.Select(e => e.Id).Should().Equal("september", "july");
    }

    [DynamoFact]
    public async Task a_cursor_continues_in_an_earlier_month()
    {
        var log = Log();
        await log.WriteAsync(Entry("september", Now));
        await log.WriteAsync(Entry("august", new DateTimeOffset(2100, 8, 30, 9, 0, 0, TimeSpan.Zero)));
        await log.WriteAsync(Entry("july", new DateTimeOffset(2100, 7, 3, 9, 0, 0, TimeSpan.Zero)));

        var first = await log.ListAsync(DeliveryFilter.All, null, 1);
        var second = await log.ListAsync(DeliveryFilter.All, first.NextCursor, 1);
        var third = await log.ListAsync(DeliveryFilter.All, second.NextCursor, 1);

        new[] { first, second, third }.SelectMany(p => p.Entries).Select(e => e.Id)
            .Should().Equal("september", "august", "july");
        third.NextCursor.Should().BeNull();
    }

    [DynamoFact]
    public async Task months_past_the_retention_are_not_read()
    {
        var log = Log(options => options.Retention = TimeSpan.FromDays(60));
        await log.WriteAsync(Entry("recent", Now));

        // Written as the clock stood then; by now it is past its retention, though DynamoDB's time to live
        // has not caught up with it yet.
        await log.WriteAsync(Entry("old", Now.AddDays(-120)));

        (await log.ListAsync(DeliveryFilter.All, null, 25)).Entries.Select(e => e.Id).Should().Equal("recent");
    }

    [DynamoFact]
    public async Task a_cursor_it_did_not_hand_out_is_refused()
    {
        var log = Log();

        var act = () => log.ListAsync(DeliveryFilter.All, "not-a-cursor", 25);

        await act.Should().ThrowAsync<FormatException>();
    }

    // ── Filters ──────────────────────────────────────────────────────────────────────────────────────

    public static TheoryData<string, DeliveryFilter> Filters => new()
    {
        { "event", DeliveryFilter.ByEvent("paddle", "evt_match") },
        { "transaction", DeliveryFilter.ByTransaction("paddle", "txn_match") },
        { "subscription", DeliveryFilter.BySubscription("paddle", "sub_match") },
        { "customer", DeliveryFilter.ByCustomer("paddle", "ctm_match") },
        { "link", DeliveryFilter.ByLink("license", "L-MATCH") },
    };

    [DynamoTheory]
    [MemberData(nameof(Filters))]
    public async Task a_filter_lists_only_the_deliveries_it_names(string name, DeliveryFilter filter)
    {
        var log = Log();
        var match = Entry("match", Now, new PaymentRefs("txn_match", "sub_match", "ctm_match"), new DeliveryLink("license", "L-MATCH")) with { EventId = "evt_match" };
        var other = Entry("other", Now.AddMinutes(-1), new PaymentRefs("txn_other", "sub_other", "ctm_other"), new DeliveryLink("license", "L-OTHER")) with { EventId = "evt_other" };
        await WriteAllAsync(log, [match, other]);

        var page = await log.ListAsync(filter, null, 25);

        page.Entries.Select(e => e.Id).Should().Equal(["match"], because: $"the {name} filter names only it");
    }

    [DynamoFact]
    public async Task a_provider_lists_only_its_own_deliveries_back_through_the_months()
    {
        var log = Log();
        await log.WriteAsync(Entry("paddle-now", Now));
        await log.WriteAsync(Entry("stripe-now", Now.AddMinutes(-1)) with { Provider = "stripe" });
        await log.WriteAsync(Entry("paddle-july", new DateTimeOffset(2100, 7, 3, 9, 0, 0, TimeSpan.Zero)));

        var paddle = await log.ListAsync(DeliveryFilter.ByProvider("paddle"), null, 25);
        var all = await log.ListAsync(DeliveryFilter.All, null, 25);

        paddle.Entries.Select(e => e.Id).Should().Equal("paddle-now", "paddle-july");
        all.Entries.Select(e => e.Id).Should().Equal("paddle-now", "stripe-now", "paddle-july");
    }

    [DynamoFact]
    public async Task a_providers_cursor_pages_through_its_deliveries_only()
    {
        var log = Log();
        await WriteAllAsync(log, Enumerable.Range(0, 6).Select(i =>
            Entry($"e{i}", Now.AddMinutes(-i)) with { Provider = i % 2 == 0 ? "paddle" : "stripe" }));

        var first = await log.ListAsync(DeliveryFilter.ByProvider("paddle"), null, 2);
        var second = await log.ListAsync(DeliveryFilter.ByProvider("paddle"), first.NextCursor, 2);

        first.Entries.Concat(second.Entries).Select(e => e.Id).Should().Equal("e0", "e2", "e4");
        second.NextCursor.Should().BeNull();
    }

    [DynamoFact]
    public async Task the_same_id_from_two_providers_is_kept_apart()
    {
        var log = Log();
        await log.WriteAsync(Entry("paddle", Now, new PaymentRefs("txn_1", "sub_1", "ctm_1")) with { EventId = "evt_1" });
        await log.WriteAsync(Entry("stripe", Now.AddMinutes(-1), new PaymentRefs("txn_1", "sub_1", "ctm_1")) with { EventId = "evt_1", Provider = "stripe" });

        (await log.ListAsync(DeliveryFilter.ByEvent("stripe", "evt_1"), null, 25)).Entries.Select(e => e.Id).Should().Equal("stripe");
        (await log.ListAsync(DeliveryFilter.BySubscription("paddle", "sub_1"), null, 25)).Entries.Select(e => e.Id).Should().Equal("paddle");
    }

    [Fact]
    public void every_key_holding_a_providers_ids_names_the_provider()
    {
        var entry = Entry("e1", Now, new PaymentRefs("txn_1", "sub_1", "ctm_1"), new DeliveryLink("license", "L-1"));

        DynamoWebhookLog.PartitionsOf(entry).Should().Equal(
            "all#2100-09",
            "provider#paddle#2100-09",
            "event#paddle#evt_e1",
            "transaction#paddle#txn_1",
            "subscription#paddle#sub_1",
            "customer#paddle#ctm_1",
            "link#license",
            "link#license#L-1");
    }

    [DynamoFact]
    public async Task a_link_type_lists_every_record_of_that_type()
    {
        var log = Log();
        await log.WriteAsync(Entry("a", Now, links: new DeliveryLink("license", "L-A")));
        await log.WriteAsync(Entry("b", Now.AddMinutes(-1), links: new DeliveryLink("license", "L-B")));
        await log.WriteAsync(Entry("c", Now.AddMinutes(-2), links: new DeliveryLink("account", "A-1")));

        var page = await log.ListAsync(DeliveryFilter.ByLink("license"), null, 25);

        page.Entries.Select(e => e.Id).Should().Equal("a", "b");
    }

    [DynamoFact]
    public async Task two_links_of_one_type_list_the_delivery_once_under_the_type()
    {
        var log = Log();
        await log.WriteAsync(Entry("a", Now, links: [new DeliveryLink("license", "L-A"), new DeliveryLink("license", "L-B")]));

        var byType = await log.ListAsync(DeliveryFilter.ByLink("license"), null, 25);
        var byRecord = await log.ListAsync(DeliveryFilter.ByLink("license", "L-B"), null, 25);

        byType.Entries.Should().ContainSingle();
        byRecord.Entries.Should().ContainSingle();
    }

    [DynamoFact]
    public async Task an_entry_with_many_links_is_written_in_more_than_one_batch()
    {
        var log = Log();
        var links = Enumerable.Range(0, 12).Select(i => new DeliveryLink($"type{i}", $"id{i}")).ToArray();

        // 2 months (every delivery, and the provider's) + 4 ids + 2 per link = 30 items, over BatchWriteItem's 25.
        await log.WriteAsync(Entry("many", Now, new PaymentRefs("txn", "sub", "ctm"), links));

        (await log.ListAsync(DeliveryFilter.ByLink("type11", "id11"), null, 25)).Entries.Should().ContainSingle();
    }

    // ── The table ────────────────────────────────────────────────────────────────────────────────────

    [DynamoFact]
    public async Task the_table_is_created_with_its_time_to_live_when_allowed()
    {
        await Log().WriteAsync(Entry("e1", Now));

        var ttl = await _client.DescribeTimeToLiveAsync(_table);

        ttl.TimeToLiveDescription.AttributeName.Should().Be("expiresAt");
        ttl.TimeToLiveDescription.TimeToLiveStatus.Value.Should().BeOneOf("ENABLED", "ENABLING");
    }

    [DynamoFact]
    public async Task a_missing_table_is_an_error_when_creating_it_is_not_allowed()
    {
        var log = Log(options => options.CreateTableIfMissing = false);

        var act = () => log.WriteAsync(Entry("e1", Now));

        await act.Should().ThrowAsync<ResourceNotFoundException>();
    }

    // ── Registration ─────────────────────────────────────────────────────────────────────────────────

    [DynamoFact]
    public async Task UseDynamoDb_writes_and_reads_through_the_apps_own_client()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_client);
        services.AddPaySignal(new ConfigurationBuilder().Build())
            .AddAdmin(admin => admin.UseDynamoDb(_table, options => options.CreateTableIfMissing = true));
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IWebhookLog>().WriteAsync(Entry("e1", DateTimeOffset.UtcNow));
        var page = await provider.GetRequiredService<IWebhookLogReader>().ListAsync(DeliveryFilter.All, null, 25);

        page.Entries.Should().ContainSingle().Which.Id.Should().Be("e1");
    }

    private sealed class WarningsLogger : ILogger
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
                Warnings.Add(formatter(state, exception));
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
