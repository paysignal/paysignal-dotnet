using System.Text;
using Microsoft.AspNetCore.Http;

namespace PaySignal.AspNetCore;

/// <summary>Reads an incoming webhook off an <see cref="HttpRequest"/>.</summary>
public static class WebhookRequestReader
{
    // The most read from the body in one go; a body under the limit is a few of these.
    private const int ChunkBytes = 16 * 1024;

    /// <summary>
    /// Reads the body as the exact text received and collects the headers. The body must not be
    /// parsed and re-serialised on the way: providers sign the raw bytes. A body larger than
    /// <paramref name="maxBodyBytes"/> is read no further than one byte past it, and not at all when
    /// its <c>Content-Length</c> already says so.
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <param name="maxBodyBytes">
    /// The largest body to read, in bytes; <see cref="PaySignalOptions.MaxWebhookBodyBytes"/> is the setting.
    /// </param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The delivery, ready for <see cref="IWebhookReceiver"/>, or null when the body is larger than
    /// <paramref name="maxBodyBytes"/>, which the route answers with 413.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBodyBytes"/> is not above 0.</exception>
    public static async Task<WebhookRequest?> ReadAsync(
        HttpRequest request,
        int maxBodyBytes = PaySignalOptions.DefaultMaxWebhookBodyBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBodyBytes);

        if (request.ContentLength > maxBodyBytes)
            return null;

        request.EnableBuffering();
        var body = await ReadTextAsync(request.Body, maxBodyBytes, cancellationToken).ConfigureAwait(false);
        if (body is null)
            return null;

        request.Body.Position = 0;

        var headers = request.Headers.Select(h => new KeyValuePair<string, string>(h.Key, h.Value.ToString()));
        return new WebhookRequest(body, headers);
    }

    /// <summary>The stream's text, or null once it runs past <paramref name="maxBytes"/>.</summary>
    private static async Task<string?> ReadTextAsync(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        // One byte past the limit is enough to know the body is over it, so no read asks for more.
        var readLimit = maxBytes + 1L;
        var chunk = new byte[(int)Math.Min(ChunkBytes, readLimit)];
        using var bytes = new MemoryStream();

        int read;
        while ((read = await stream
            .ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, readLimit - bytes.Length)), cancellationToken)
            .ConfigureAwait(false)) > 0)
        {
            bytes.Write(chunk, 0, read);
            if (bytes.Length > maxBytes)
                return null;
        }

        bytes.Position = 0;
        using var reader = new StreamReader(bytes, Encoding.UTF8);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }
}
