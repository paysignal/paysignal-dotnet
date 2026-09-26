using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace PaySignal.Paddle;

/// <summary>
/// Calls Paddle's API through the named client, and turns every way a call can go wrong into a
/// <see cref="PaySignalException"/> that says which call it was.
/// </summary>
internal sealed class PaddleApiClient(IHttpClientFactory httpClientFactory, IOptions<PaddleOptions> options)
{
    public const string HttpClientName = "paddle";

    /// <summary>
    /// Sends one request and returns the response's <c>data</c> object. A response with no
    /// <c>data</c> object, such as an empty success, returns an element of kind
    /// <see cref="JsonValueKind.Undefined"/>.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path under the API's base address.</param>
    /// <param name="body">The JSON body, or null for none.</param>
    /// <param name="operation">What the call is for, in words, for the error message.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="PaySignalException">Paddle is not configured, refused the call, or sent a reply that is not JSON.</exception>
    public async Task<JsonElement> SendAsync(
        HttpMethod method, string path, JsonNode? body, string operation, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            throw new PaySignalException(
                $"Paddle is not configured: PaySignal:Paddle:ApiKey is empty, so it cannot {operation}.");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);

        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new PaySignalException(
                $"Paddle refused to {operation}: {(int)response.StatusCode} {response.StatusCode} — {responseBody}");
        }

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            return document.RootElement.ObjectOf("data") is { } data ? data.Clone() : default;
        }
        catch (JsonException exception)
        {
            throw new PaySignalException($"Paddle's reply to {operation} was not JSON.", exception);
        }
    }
}
