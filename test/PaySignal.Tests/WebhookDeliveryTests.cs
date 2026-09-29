using FluentAssertions;
using Microsoft.Extensions.Logging;
using PaySignal.Log;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

public class WebhookDeliveryTests
{
    private readonly CapturedLogs _logs = [];

    private WebhookDelivery Delivery() => new(LoggerFactory.Create(logging => logging.AddProvider(_logs.Provider)).CreateLogger<WebhookDelivery>());

    [Theory]
    [InlineData("License")]
    [InlineData("1license")]
    [InlineData("license:v2")]
    [InlineData("license#2")]
    [InlineData("")]
    [InlineData("a-type-name-that-runs-past-32-chars")]
    public void a_link_type_that_is_not_a_short_lowercase_token_is_refused(string type)
    {
        var act = () => Delivery().Link(type, "L-1");

        act.Should().Throw<ArgumentException>().WithParameterName("type");
    }

    [Theory]
    [InlineData("license")]
    [InlineData("account-member")]
    [InlineData("seat_2")]
    public void a_short_lowercase_token_is_a_link_type(string type)
    {
        var delivery = Delivery();

        delivery.Link(type, "L-1");

        delivery.Links.Should().Equal(new DeliveryLink(type, "L-1"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("L-1\n")]
    public void a_link_id_that_is_empty_or_holds_a_control_character_is_refused(string id)
    {
        var act = () => Delivery().Link("license", id);

        act.Should().Throw<ArgumentException>().WithParameterName("id");
    }

    [Fact]
    public void a_link_id_longer_than_128_characters_is_refused()
    {
        var act = () => Delivery().Link("license", new string('x', 129));

        act.Should().Throw<ArgumentException>().WithParameterName("id");
    }

    [Fact]
    public void the_same_record_linked_twice_is_kept_once()
    {
        var delivery = Delivery();

        delivery.Link("license", "L-1");
        delivery.Link("license", "L-1");

        delivery.Links.Should().ContainSingle();
    }

    [Fact]
    public void links_past_the_cap_are_left_out_with_a_warning_rather_than_failing_the_handler()
    {
        var delivery = Delivery();

        for (var i = 0; i <= WebhookDelivery.MaxLinks; i++)
            delivery.Link("license", $"L-{i}");

        delivery.Links.Should().HaveCount(WebhookDelivery.MaxLinks);
        _logs.Should().ContainSingle().Which.Should().Be(new LogLine(
            LogLevel.Warning,
            "A handler linked more than 10 records to one delivery; license L-10 is left out of the delivery log.",
            null));
    }
}
