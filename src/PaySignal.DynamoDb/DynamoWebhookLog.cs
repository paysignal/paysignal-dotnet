using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Logging;
using PaySignal.Log;

namespace PaySignal.DynamoDb;

/// <summary>
/// The delivery log in one DynamoDB table: string partition key <c>pk</c>, string sort key <c>sk</c>, time to
/// live on <c>expiresAt</c>. Each entry is written whole under every key a filter reads it by, so any page is
/// one query with no second read — <c>all#{yyyy-MM}</c> (every delivery, by month of arrival),
/// <c>provider#{provider}#{yyyy-MM}</c> (one provider's, by month), <c>event#{provider}#{id}</c>,
/// <c>transaction#{provider}#{id}</c>, <c>subscription#{provider}#{id}</c>, <c>customer#{provider}#{id}</c>,
/// <c>link#{type}</c> and <c>link#{type}#{id}</c>. The sort key is the arrival time then the entry's id, so
/// every partition reads newest first, and it is the cursor too.
/// </summary>
/// <remarks>
/// <para>
/// The provider is in every key that holds a provider's own ids, and has a month key of its own, so one
/// provider's volume never crowds another's out of a window read such as Reconciliation's. A link names the
/// app's own record, whichever provider paid for it, so its keys name none.
/// </para>
/// <para>
/// Deliveries go under a month rather than under one key for ever, so a key's partition stays bounded, and
/// not under a day: a quiet log, a few deliveries a week, would have a page walk dozens of empty days. A
/// month keeps a page to a query or two. The current month's key still takes every write, which webhook
/// volumes never come near DynamoDB's limit for.
/// </para>
/// </remarks>
internal sealed class DynamoWebhookLog : IWebhookLog, IWebhookLogReader
{
    private const int MaxBatchSize = 25;   // BatchWriteItem's own limit.
    private const int MaxWriteAttempts = 4;
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    private static readonly JsonSerializerOptions EntryJson = new(JsonSerializerDefaults.Web)
    {
        // Names, not numbers: an entry written by this version must read back after an enum grows.
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    private readonly Lazy<IAmazonDynamoDB> _client;
    private readonly string _tableName;
    private readonly DynamoLogOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _tableGate = new(1, 1);
    private bool _tableReady;

    /// <param name="client">
    /// Made on first use, not when the store is: a client the SDK cannot configure (no region) then fails a
    /// log write, which the receiver catches, rather than the resolution of the receiver itself.
    /// </param>
    /// <param name="tableName">The table's full name.</param>
    /// <param name="options">Retention and whether the table may be created.</param>
    /// <param name="time">The clock a listing counts the retention back from.</param>
    /// <param name="logger">For the table's creation, and an item no entry could be read from.</param>
    public DynamoWebhookLog(
        Func<IAmazonDynamoDB> client, string tableName, DynamoLogOptions options, TimeProvider time, ILogger logger)
    {
        _client = new Lazy<IAmazonDynamoDB>(client);
        _tableName = tableName;
        _options = options;
        _time = time;
        _logger = logger;
    }

    public async Task WriteAsync(WebhookLogEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

        var sortKey = SortKeyOf(entry);
        var body = JsonSerializer.Serialize(entry, EntryJson);
        var expiresAt = entry.ReceivedAt.Add(_options.Retention).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        // Distinct: two links of one type share their by-type key, and one request may not put a key twice.
        var requests = PartitionsOf(entry)
            .Distinct(StringComparer.Ordinal)
            .Select(partition => new WriteRequest
            {
                PutRequest = new PutRequest
                {
                    Item = new Dictionary<string, AttributeValue>
                    {
                        ["pk"] = new() { S = partition },
                        ["sk"] = new() { S = sortKey },
                        ["entry"] = new() { S = body },
                        ["expiresAt"] = new() { N = expiresAt },
                    },
                },
            })
            .ToList();

        foreach (var batch in requests.Chunk(MaxBatchSize))
            await WriteBatchAsync([.. batch], cancellationToken).ConfigureAwait(false);
    }

    public async Task<DeliveryPage> ListAsync(
        DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        var cursorTime = cursor is null ? (DateTime?)null : TimeOfCursor(cursor);

        await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

        // One more than a page, so a full last page does not offer an empty one after it.
        var wanted = pageSize + 1;
        var found = new List<WebhookLogEntry>();

        if (filter.Kind is DeliveryFilterKind.All or DeliveryFilterKind.Provider)
        {
            // Month by month back from the cursor's, or from this one, as far as anything can still be kept.
            var now = _time.GetUtcNow().UtcDateTime;
            var month = MonthOf(cursorTime ?? now);
            var oldest = MonthOf(now - _options.Retention);

            for (; found.Count < wanted && month >= oldest; month = month.AddMonths(-1))
            {
                var partition = filter.Provider is { } provider ? ProviderPartition(provider, month) : AllPartition(month);
                found.AddRange(await QueryAsync(partition, cursor, wanted - found.Count, cancellationToken).ConfigureAwait(false));
            }
        }
        else
        {
            found.AddRange(await QueryAsync(PartitionOf(filter), cursor, wanted, cancellationToken).ConfigureAwait(false));
        }

        var entries = found.Take(pageSize).ToList();
        return new DeliveryPage(entries, found.Count > pageSize ? SortKeyOf(entries[^1]) : null);
    }

    // ── Keys ─────────────────────────────────────────────────────────────────────────────────────────

    internal static IEnumerable<string> PartitionsOf(WebhookLogEntry entry)
    {
        var month = MonthOf(entry.ReceivedAt.UtcDateTime);
        var provider = entry.Provider;
        yield return AllPartition(month);
        yield return ProviderPartition(provider, month);

        if (entry.EventId is { } eventId)
            yield return IdPartition("event", provider, eventId);
        if (entry.Refs?.TransactionId is { } transactionId)
            yield return IdPartition("transaction", provider, transactionId);
        if (entry.Refs?.SubscriptionId is { } subscriptionId)
            yield return IdPartition("subscription", provider, subscriptionId);
        if (entry.Refs?.CustomerId is { } customerId)
            yield return IdPartition("customer", provider, customerId);

        // A link type holds no "#", so link#{type} and link#{type}#{id} can never collide.
        foreach (var link in entry.Links)
        {
            yield return $"link#{link.Type}";
            yield return $"link#{link.Type}#{link.Id}";
        }
    }

    private static string PartitionOf(DeliveryFilter filter) => filter.Kind switch
    {
        DeliveryFilterKind.Link when filter.LinkId is null => $"link#{filter.Value}",
        DeliveryFilterKind.Link => $"link#{filter.Value}#{filter.LinkId}",
        DeliveryFilterKind.Event => IdPartition("event", filter),
        DeliveryFilterKind.Transaction => IdPartition("transaction", filter),
        DeliveryFilterKind.Subscription => IdPartition("subscription", filter),
        DeliveryFilterKind.Customer => IdPartition("customer", filter),
        _ => throw new ArgumentOutOfRangeException(nameof(filter), filter.Kind, "Not a filter that reads a single partition."),
    };

    // DeliveryFilter makes an id filter only with both a provider and an id, so neither is ever missing here.
    private static string IdPartition(string kind, DeliveryFilter filter) =>
        filter is { Provider: { } provider, Value: { } id }
            ? IdPartition(kind, provider, id)
            : throw new ArgumentException($"A {kind} filter names no provider or no id.", nameof(filter));

    private static string AllPartition(DateTime month) => $"all#{MonthText(month)}";

    // The month is fixed-length and last, so even an unknown provider's name, which comes from the URL and
    // may hold a "#", cannot make one provider's key read as another's.
    private static string ProviderPartition(string provider, DateTime month) => $"provider#{provider}#{MonthText(month)}";

    private static string IdPartition(string kind, string provider, string id) => $"{kind}#{provider}#{id}";

    private static string MonthText(DateTime month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static DateTime MonthOf(DateTime time) => new(time.Year, time.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    private static string SortKeyOf(WebhookLogEntry entry) =>
        $"{entry.ReceivedAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}#{entry.Id}";

    private static DateTime TimeOfCursor(string cursor)
    {
        var hash = cursor.IndexOf('#');
        if (hash < 0 || !DateTime.TryParseExact(
                cursor[..hash], TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
            throw new FormatException("The cursor is not one this delivery log handed out.");

        return time;
    }

    // ── DynamoDB calls ───────────────────────────────────────────────────────────────────────────────

    private async Task<List<WebhookLogEntry>> QueryAsync(
        string partition, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, AttributeValue> { [":pk"] = new() { S = partition } };
        if (cursor is not null)
            values[":cursor"] = new AttributeValue { S = cursor };

        var entries = new List<WebhookLogEntry>();
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var response = await _client.Value.QueryAsync(new QueryRequest
            {
                TableName = _tableName,
                KeyConditionExpression = cursor is null ? "pk = :pk" : "pk = :pk AND sk < :cursor",
                ExpressionAttributeValues = values,
                ScanIndexForward = false,
                Limit = limit - entries.Count,
                ExclusiveStartKey = startKey,
            }, cancellationToken).ConfigureAwait(false);

            entries.AddRange(response.Items.Select(ReadEntry).OfType<WebhookLogEntry>());
            startKey = response.LastEvaluatedKey is { Count: > 0 } last ? last : null;
        }
        while (startKey is not null && entries.Count < limit);

        return entries;
    }

    /// <summary>
    /// The entry an item holds, or null, with a warning, for one this version cannot read: written by a newer
    /// version with a value this one does not know (before a rollback, say), or damaged by hand. Skipped
    /// rather than thrown, since one such item would otherwise fail every page whose window holds it.
    /// </summary>
    private WebhookLogEntry? ReadEntry(Dictionary<string, AttributeValue> item)
    {
        try
        {
            if (item.TryGetValue("entry", out var entry) && entry.S is { } json
                && JsonSerializer.Deserialize<WebhookLogEntry>(json, EntryJson) is { } read)
                return read;
        }
        catch (JsonException exception)
        {
            WarnUnreadable(item, exception);
            return null;
        }

        WarnUnreadable(item, exception: null);
        return null;
    }

    private void WarnUnreadable(Dictionary<string, AttributeValue> item, Exception? exception) =>
        _logger.LogWarning(
            exception,
            "Skipped a delivery log item in {Table} that holds no entry this version can read ({Partition}, {SortKey}).",
            _tableName, item.GetValueOrDefault("pk")?.S, item.GetValueOrDefault("sk")?.S);

    /// <summary>
    /// A batch, retrying what DynamoDB hands back unprocessed when the table is throttled, with a short
    /// backoff between attempts.
    /// </summary>
    private async Task WriteBatchAsync(List<WriteRequest> batch, CancellationToken cancellationToken)
    {
        var pending = new Dictionary<string, List<WriteRequest>> { [_tableName] = batch };

        for (var attempt = 1; ; attempt++)
        {
            var response = await _client.Value
                .BatchWriteItemAsync(new BatchWriteItemRequest { RequestItems = pending }, cancellationToken)
                .ConfigureAwait(false);

            if (response.UnprocessedItems is not { Count: > 0 } unprocessed)
                return;

            if (attempt == MaxWriteAttempts)
            {
                throw new PaySignalException(
                    $"DynamoDB left {unprocessed.Values.Sum(requests => requests.Count)} of a delivery's log items "
                    + $"unwritten in {_tableName} after {MaxWriteAttempts} attempts; the table is throttled.");
            }

            pending = unprocessed;
            await Task.Delay(TimeSpan.FromMilliseconds(50 << attempt), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task EnsureTableAsync(CancellationToken cancellationToken)
    {
        if (!_options.CreateTableIfMissing || _tableReady)
            return;

        await _tableGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_tableReady)
                return;

            try
            {
                await _client.Value.DescribeTableAsync(_tableName, cancellationToken).ConfigureAwait(false);
            }
            catch (ResourceNotFoundException)
            {
                await CreateTableAsync(cancellationToken).ConfigureAwait(false);
            }

            _tableReady = true;
        }
        finally
        {
            _tableGate.Release();
        }
    }

    private async Task CreateTableAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Creating the delivery log table {Table}, since CreateTableIfMissing is on. That is for local development only.",
            _tableName);

        var client = _client.Value;
        try
        {
            await client.CreateTableAsync(new CreateTableRequest
            {
                TableName = _tableName,
                AttributeDefinitions = [new("pk", ScalarAttributeType.S), new("sk", ScalarAttributeType.S)],
                KeySchema = [new("pk", KeyType.HASH), new("sk", KeyType.RANGE)],
                BillingMode = BillingMode.PAY_PER_REQUEST,
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (ResourceInUseException)
        {
            // Another instance created it first; it sets the time to live as well.
            return;
        }

        // Time to live can only be set once the table is active.
        for (var check = 0; check < 20; check++)
        {
            var described = await client.DescribeTableAsync(_tableName, cancellationToken).ConfigureAwait(false);
            if (described.Table.TableStatus == TableStatus.ACTIVE)
                break;

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
        }

        await client.UpdateTimeToLiveAsync(new UpdateTimeToLiveRequest
        {
            TableName = _tableName,
            TimeToLiveSpecification = new TimeToLiveSpecification { AttributeName = "expiresAt", Enabled = true },
        }, cancellationToken).ConfigureAwait(false);
    }
}
