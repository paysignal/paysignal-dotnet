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

    private static async Task<WebhookRequest> ReadAsync(HttpRequest request, int maxBodyBytes = PaySignalOptions.DefaultMaxWebhookBodyBytes) =>
        (await WebhookRequestReader.ReadAsync(request, maxBodyBytes)).Should().BeOfType<WebhookRequest>().Subject;

    [Fact]
    public async Task the_body_is_read_exactly_as_received()
    {
        // Providers sign the raw bytes, so whitespace and key order must survive.
        const string body = "{ \"b\":1,  \"a\":2 }\n";

        var webhook = await ReadAsync(RequestWith(body).Request);

        webhook.Body.Should().Be(body);
    }

    [Fact]
    public async Task the_headers_are_carried_across()
    {
        var webhook = await ReadAsync(RequestWith("{}").Request);

        webhook.Header("Paddle-Signature").Should().Be("ts=1;h1=ab");
    }

    [Fact]
    public async Task the_body_can_be_read_again_afterwards()
    {
        var context = RequestWith("{\"id\":1}");

        await ReadAsync(context.Request);

        context.Request.Body.Position.Should().Be(0);
    }

    [Fact]
    public async Task a_body_of_exactly_the_limit_is_read()
    {
        var body = new string('x', 1000);

        var webhook = await ReadAsync(RequestWith(body).Request, maxBodyBytes: 1000);

        webhook.Body.Should().Be(body);
    }

    [Fact]
    public async Task a_body_over_the_limit_gives_nothing_and_is_read_no_further_than_one_byte_past_it()
    {
        // No Content-Length, as with a chunked request: only reading tells the size.
        var endless = new EndlessBody();
        var context = new DefaultHttpContext();
        context.Request.Body = endless;

        var webhook = await WebhookRequestReader.ReadAsync(context.Request, maxBodyBytes: 1000);

        webhook.Should().BeNull();
        endless.BytesRead.Should().Be(1001);
    }

    [Fact]
    public async Task a_body_whose_declared_length_is_over_the_limit_is_not_read_at_all()
    {
        var endless = new EndlessBody();
        var context = new DefaultHttpContext();
        context.Request.Body = endless;
        context.Request.ContentLength = 1001;

        var webhook = await WebhookRequestReader.ReadAsync(context.Request, maxBodyBytes: 1000);

        webhook.Should().BeNull();
        endless.BytesRead.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task a_limit_that_is_not_above_zero_is_refused(int maxBodyBytes)
    {
        var read = () => WebhookRequestReader.ReadAsync(RequestWith("{}").Request, maxBodyBytes);

        await read.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    /// <summary>A body that never ends, counting how much of it was read.</summary>
    private sealed class EndlessBody : Stream
    {
        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            buffer.AsSpan(offset, count).Fill((byte)'x');
            BytesRead += count;
            return count;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            buffer.Span.Fill((byte)'x');
            BytesRead += buffer.Length;
            return ValueTask.FromResult(buffer.Length);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
