using FluentAssertions;

namespace PaySignal.Tests;

public class WebhookRequestTests
{
    [Fact]
    public void a_header_is_found_without_regard_to_case()
    {
        var request = new WebhookRequest("{}", [new("Paddle-Signature", "ts=1;h1=ab")]);

        request.Header("paddle-signature").Should().Be("ts=1;h1=ab");
    }

    [Fact]
    public void a_header_that_was_not_sent_is_null()
    {
        new WebhookRequest("{}", []).Header("Paddle-Signature").Should().BeNull();
    }

    [Fact]
    public void the_body_is_kept_exactly_as_received()
    {
        const string body = "{ \"id\" :  \"txn_1\" }\n";

        new WebhookRequest(body, []).Body.Should().Be(body);
    }
}
