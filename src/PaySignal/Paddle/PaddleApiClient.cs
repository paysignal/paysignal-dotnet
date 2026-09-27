using System.Net;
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
    /// <param name="permission">
    /// The API key permission the call needs, such as <c>transaction.write</c>. Named in the error when Paddle
    /// answers 403, which it does for a valid key that lacks the permission.
    /// </param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="PaySignalException">Paddle is not configured, refused the call, or sent a reply that is not JSON.</exception>
    public async Task<JsonElement> SendAsync(
        HttpMethod method, string path, JsonNode? body, string operation, string permission, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            throw new PaySignalException(
                $"Paddle is not configured: the ApiKey setting is empty, so it cannot {operation}.");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);

        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            // Which host was called is what a 401 or 403 cannot say for itself: the same refusal comes
            // from a key for the other environment and from a key without the permission.
            var host = client.BaseAddress?.Host ?? "(no address)";
            var mismatch = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? EnvironmentMismatch(options.Value.ApiKey, host)
                : null;

            var permissionHint = response.StatusCode == HttpStatusCode.Forbidden
                ? $", which usually means the API key lacks the permission for this call ({permission})"
                : string.Empty;

            throw new PaySignalException(
                $"Paddle refused to {operation} at {host}{(mismatch is null ? string.Empty : $" ({mismatch})")}: "
                + $"{(int)response.StatusCode} {response.StatusCode}{permissionHint} — {responseBody}");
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

    /// <summary>
    /// Says so when the key and the host are for different Paddle environments. A sandbox key contains
    /// <c>_sdbx_</c> and a live key made since May 2025 contains <c>_live_</c>; an older live key has neither
    /// and is never called a mismatch. Reads the key, and never repeats any of it.
    /// </summary>
    private static string? EnvironmentMismatch(string? apiKey, string host)
    {
        if (string.IsNullOrEmpty(apiKey))
            return null;

        var sandboxHost = host.StartsWith("sandbox-", StringComparison.OrdinalIgnoreCase);

        if (apiKey.Contains("_sdbx_", StringComparison.Ordinal) && !sandboxHost)
            return "the ApiKey is a sandbox key, but ApiUrl is not the sandbox API";

        if (apiKey.Contains("_live_", StringComparison.Ordinal) && sandboxHost)
            return "the ApiKey is a live key, but ApiUrl is the sandbox API";

        return null;
    }
}
