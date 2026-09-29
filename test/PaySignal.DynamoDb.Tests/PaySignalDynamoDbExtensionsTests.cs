using FluentAssertions;
using PaySignal.AspNetCore;

namespace PaySignal.DynamoDb.Tests;

/// <summary>Registration checks that need no database, kept apart from the tests that drop a table afterwards.</summary>
public class PaySignalDynamoDbExtensionsTests
{
    [Fact]
    public void a_retention_that_is_not_positive_is_refused()
    {
        var act = () => new AdminOptions().UseDynamoDb("log", options => options.Retention = TimeSpan.Zero);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void a_table_name_is_required()
    {
        var act = () => new AdminOptions().UseDynamoDb(" ");

        act.Should().Throw<ArgumentException>();
    }
}
