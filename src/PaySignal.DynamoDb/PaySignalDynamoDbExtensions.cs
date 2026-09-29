using Amazon.DynamoDBv2;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PaySignal.AspNetCore;

namespace PaySignal.DynamoDb;

/// <summary>Keeping PaySignal's delivery log in DynamoDB.</summary>
public static class PaySignalDynamoDbExtensions
{
    /// <summary>
    /// Keeps the delivery log in the DynamoDB table <paramref name="tableName"/>, through the app's own
    /// registered <see cref="IAmazonDynamoDB"/>, so it uses the app's region, credentials and endpoint; or
    /// through the SDK's default client when the app registered none. The table is the app's to create, in
    /// its own infrastructure — see the README for its shape — unless
    /// <see cref="DynamoLogOptions.CreateTableIfMissing"/> is on for local development.
    /// </summary>
    /// <param name="admin">The admin area's options.</param>
    /// <param name="tableName">The table's full name.</param>
    /// <param name="configure">Changes the retention, or turns on creating the table locally.</param>
    /// <returns>The same options, for chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The retention is not positive.</exception>
    public static AdminOptions UseDynamoDb(
        this AdminOptions admin, string tableName, Action<DynamoLogOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(admin);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        var options = new DynamoLogOptions();
        configure?.Invoke(options);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Retention, TimeSpan.Zero, nameof(configure));

        return admin.UseLog(services => new DynamoWebhookLog(
            () => services.GetService<IAmazonDynamoDB>() ?? new AmazonDynamoDBClient(),
            tableName,
            options,
            services.GetService<TimeProvider>() ?? TimeProvider.System,
            services.GetService<ILoggerFactory>()?.CreateLogger<DynamoWebhookLog>() ?? NullLogger<DynamoWebhookLog>.Instance));
    }
}
