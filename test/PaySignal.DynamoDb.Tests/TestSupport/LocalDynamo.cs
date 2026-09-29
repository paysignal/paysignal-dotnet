using System.Net.Sockets;
using Amazon.DynamoDBv2;
using Amazon.Runtime;

namespace PaySignal.DynamoDb.Tests.TestSupport;

/// <summary>
/// DynamoDB Local, at <c>DYNAMODB_URL</c> or http://localhost:8000. CI starts one as a service; on a
/// developer's machine it is the shared container in <c>_local</c>, and the tests skip when it is not up.
/// </summary>
internal static class LocalDynamo
{
    public static readonly Uri Url = new(Environment.GetEnvironmentVariable("DYNAMODB_URL") ?? "http://localhost:8000");

    private static readonly Lazy<bool> Reachable = new(() =>
    {
        try
        {
            using var socket = new TcpClient();
            return socket.ConnectAsync(Url.Host, Url.Port).Wait(TimeSpan.FromSeconds(1));
        }
        catch (Exception exception) when (exception is SocketException or AggregateException)
        {
            return false;
        }
    });

    /// <summary>
    /// Why a test needing the database skips, or null to run it. Never skipped in CI (which sets <c>CI</c>),
    /// where a missing database is a broken build rather than a reason to pass.
    /// </summary>
    public static string? SkipReason =>
        Reachable.Value || Environment.GetEnvironmentVariable("CI") is not null
            ? null
            : $"DynamoDB Local is not reachable at {Url}; start it with `docker compose up -d dynamodb` in _local.";

    // DynamoDB Local accepts any credentials, but the SDK insists on having some.
    public static IAmazonDynamoDB Client() =>
        new AmazonDynamoDBClient(new BasicAWSCredentials("local", "local"), new AmazonDynamoDBConfig { ServiceURL = Url.ToString() });

    /// <summary>A table name no other test run uses, so runs never see each other's rows.</summary>
    public static string NewTableName() => $"paysignal-test-log-{Guid.NewGuid():N}";
}

/// <summary>A fact that needs DynamoDB Local: see <see cref="LocalDynamo.SkipReason"/>.</summary>
internal sealed class DynamoFactAttribute : FactAttribute
{
    public DynamoFactAttribute()
    {
        Skip = LocalDynamo.SkipReason;
    }
}

/// <summary>The theory form of <see cref="DynamoFactAttribute"/>.</summary>
internal sealed class DynamoTheoryAttribute : TheoryAttribute
{
    public DynamoTheoryAttribute()
    {
        Skip = LocalDynamo.SkipReason;
    }
}
