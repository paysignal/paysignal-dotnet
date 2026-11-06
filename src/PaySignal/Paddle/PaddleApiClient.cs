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

    /// <summary>The version of Paddle's API every call asks for, in the <c>Paddle-Version</c> header.</summary>
    public const string ApiVersion = "1";

    // Paddle's error reply says what was wrong, but nothing bounds its size, and the message goes wherever
    // the app logs it.
    internal const int MaxReplyInMessage = 2048;

    /// <summary>
    /// How many pages of 200 a list reads at most. More than a few pages is not something any of PaySignal's
    /// reads expects; the cap keeps a Paddle that always says "has more" from looping for ever.
    /// </summary>
    internal const int MaxListPages = 10;

    /// <summary>How many entities a list asks Paddle for per page: its maximum.</summary>
    internal const int ListPageSize = 200;

    /// <summary>How long a call waits for Paddle before it gives up.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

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
        var root = await SendForRootAsync(method, path, body, operation, permission, cancellationToken).ConfigureAwait(false);
        return root.ObjectOf("data") is { } data ? data : default;
    }

    /// <summary>
    /// Reads one entity and returns the response's <c>data</c> object, or null when Paddle answers 404: it has no
    /// entity at that path, as for the demo ids of an event its simulator sent. Any other refusal throws, as
    /// <see cref="SendAsync"/> does.
    /// </summary>
    /// <param name="path">The path under the API's base address, with its query string.</param>
    /// <param name="operation">What the call is for, in words, for the error message.</param>
    /// <param name="permission">The API key permission the call needs, named in the error on a 403.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="PaySignalException">
    /// Paddle is not configured, refused the call other than with a 404, or sent a reply that is not JSON or has
    /// no <c>data</c> object.
    /// </exception>
    public async Task<JsonElement?> FindAsync(
        string path, string operation, string permission, CancellationToken cancellationToken)
    {
        if (await SendForRootOrNotFoundAsync(HttpMethod.Get, path, body: null, operation, permission, notFoundIsAnswer: true, cancellationToken)
                .ConfigureAwait(false) is not { } root)
            return null;

        return root.ObjectOf("data") ?? throw new PaySignalException($"Paddle's reply to {operation} had no data in it.");
    }

    /// <summary>
    /// The entities of a list endpoint, page by page, up to <see cref="MaxListPages"/> pages. Pages by the
    /// last id seen rather than following Paddle's <c>next</c> link: that link is a full URL, and the key must
    /// never be sent anywhere but the configured API.
    /// </summary>
    /// <param name="path">The list's path, with no query string.</param>
    /// <param name="operation">What the call is for, in words, for the error message.</param>
    /// <param name="permission">The API key permission the call needs, named in the error on a 403.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <param name="query">
    /// Extra query parameters, such as filtering by event type or date range. Values are escaped; a
    /// caller that wants Paddle's array-filter form (such as <c>event_type</c>) joins the values with
    /// commas itself.
    /// </param>
    /// <returns>
    /// The entities read, and whether Paddle still had more when the cap was reached. A caller that draws a
    /// conclusion from what is missing from the list checks that first.
    /// </returns>
    /// <exception cref="PaySignalException">Paddle is not configured, refused a call, or sent a reply that is not JSON.</exception>
    public async Task<PaddleList> ListAsync(
        string path, string operation, string permission, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? query = null)
    {
        var extraQuery = query is null
            ? string.Empty
            : string.Concat(query.Select(pair => $"&{pair.Key}={Uri.EscapeDataString(pair.Value)}"));

        var entities = new List<JsonElement>();
        string? after = null;

        for (var page = 0; page < MaxListPages; page++)
        {
            var pageQuery = after is null
                ? $"?per_page={ListPageSize}{extraQuery}"
                : $"?per_page={ListPageSize}&after={Uri.EscapeDataString(after)}{extraQuery}";
            var root = await SendForRootAsync(HttpMethod.Get, path + pageQuery, body: null, operation, permission, cancellationToken)
                .ConfigureAwait(false);

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Array)
            {
                throw new PaySignalException($"Paddle's reply to {operation} had no list in it.");
            }

            entities.AddRange(data.EnumerateArray());

            var hasMore = root.ObjectOf("meta")?.ObjectOf("pagination") is { } pagination
                && pagination.TryGetProperty("has_more", out var more)
                && more.ValueKind == JsonValueKind.True;
            if (!hasMore)
                return new PaddleList(entities, Truncated: false);

            // An event's id is its event_id; every other entity's is its id.
            after = entities.Count > 0 ? entities[^1].TextOf("id") ?? entities[^1].TextOf("event_id") : null;
            if (after is null)
                return new PaddleList(entities, Truncated: true);   // More, with nothing to ask for it by.
        }

        return new PaddleList(entities, Truncated: true);
    }

    /// <summary>The whole reply, parsed and detached from its document.</summary>
    private async Task<JsonElement> SendForRootAsync(
        HttpMethod method, string path, JsonNode? body, string operation, string permission, CancellationToken cancellationToken) =>
        // Null only for a 404 with notFoundIsAnswer set, which this call doesn't set.
        await SendForRootOrNotFoundAsync(method, path, body, operation, permission, notFoundIsAnswer: false, cancellationToken)
            .ConfigureAwait(false)
        ?? default;

    /// <summary>
    /// The whole reply, parsed and detached from its document, or null for a 404 when
    /// <paramref name="notFoundIsAnswer"/> is set.
    /// </summary>
    private async Task<JsonElement?> SendForRootOrNotFoundAsync(
        HttpMethod method,
        string path,
        JsonNode? body,
        string operation,
        string permission,
        bool notFoundIsAnswer,
        CancellationToken cancellationToken)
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

        if (notFoundIsAnswer && response.StatusCode == HttpStatusCode.NotFound)
            return null;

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
                + $"{(int)response.StatusCode} {response.StatusCode}{permissionHint} — {Excerpt(responseBody)}");
        }

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            return document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            throw new PaySignalException($"Paddle's reply to {operation} was not JSON.", exception);
        }
    }

    /// <summary>The reply as it is, or its start when it runs past <see cref="MaxReplyInMessage"/>.</summary>
    internal static string Excerpt(string reply)
    {
        if (reply.Length <= MaxReplyInMessage)
            return reply;

        // Never half a surrogate pair, which would print as a broken character.
        var cut = char.IsHighSurrogate(reply[MaxReplyInMessage - 1]) ? MaxReplyInMessage - 1 : MaxReplyInMessage;
        return $"{reply[..cut]}… (cut at {cut} of {reply.Length} characters)";
    }

    /// <summary>
    /// Says so when the key and the host are for different Paddle environments. A sandbox key contains
    /// <c>_sdbx_</c> and a live key made since May 2025 contains <c>_live_</c>; an older live key has neither
    /// and is never called a mismatch. Reads the key, and never repeats any of it.
    /// </summary>
    internal static string? EnvironmentMismatch(string? apiKey, string host)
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
