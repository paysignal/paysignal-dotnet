using System.Text;
using Microsoft.AspNetCore.Http;

namespace PaySignal.AspNetCore;

/// <summary>Reads an incoming webhook off an <see cref="HttpRequest"/>.</summary>
public static class WebhookRequestReader
{
    /// <summary>
    /// Reads the body as the exact text received and collects the headers. The body must not be
    /// parsed and re-serialised on the way: providers sign the raw bytes.
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The delivery, ready for <see cref="IWebhookReceiver"/>.</returns>
    public static async Task<WebhookRequest> ReadAsync(HttpRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        request.EnableBuffering();
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        request.Body.Position = 0;

        var headers = request.Headers.Select(h => new KeyValuePair<string, string>(h.Key, h.Value.ToString()));
        return new WebhookRequest(body, headers);
    }
}
