using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using PaySignal.AspNetCore;

namespace PaySignal.Tests.AspNetCore;

public class WebhookRequestReaderTests
{
    private static DefaultHttpContext RequestWith(string body)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.Headers["Paddle-Signature"] = "ts=1;h1=ab";
        return context;
    }

    [Fact]
    public async Task the_body_is_read_exactly_as_received()
    {
        // Providers sign the raw bytes, so whitespace and key order must survive.
        const string body = "{ \"b\":1,  \"a\":2 }\n";

        var webhook = await WebhookRequestReader.ReadAsync(RequestWith(body).Request);

        webhook.Body.Should().Be(body);
    }

    [Fact]
    public async Task the_headers_are_carried_across()
    {
        var webhook = await WebhookRequestReader.ReadAsync(RequestWith("{}").Request);

        webhook.Header("Paddle-Signature").Should().Be("ts=1;h1=ab");
    }

    [Fact]
    public async Task the_body_can_be_read_again_afterwards()
    {
        var context = RequestWith("{\"id\":1}");

        await WebhookRequestReader.ReadAsync(context.Request);

        context.Request.Body.Position.Should().Be(0);
    }
}
