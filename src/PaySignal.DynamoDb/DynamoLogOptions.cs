namespace PaySignal.DynamoDb;

/// <summary>How the delivery log uses its DynamoDB table.</summary>
public sealed class DynamoLogOptions
{
    /// <summary>
    /// How long an entry is kept before DynamoDB's time to live deletes it. 90 days by default: long enough
    /// to look back over a quarter's renewals, short enough that the table stays small.
    /// </summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(90);

    /// <summary>
    /// Creates the table on first use when it does not exist. For local development only: a deployed app
    /// creates the table in its own infrastructure, since a running service should not hold
    /// <c>dynamodb:CreateTable</c>. Off by default.
    /// </summary>
    public bool CreateTableIfMissing { get; set; }
}
