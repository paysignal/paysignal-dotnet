using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace PaySignal.Stripe;

/// <summary>What a Stripe list call read.</summary>
/// <param name="Items">The objects, in the order Stripe listed them, newest first.</param>
/// <param name="Truncated">
/// True when Stripe still had more at the page cap, so the list is incomplete: something missing from it may simply
/// not have been read.
/// </param>
internal sealed record StripeList(IReadOnlyList<JsonElement> Items, bool Truncated);

/// <summary>
/// Calls Stripe's API through the named client, and turns every way a call can go wrong into a
/// <see cref="PaySignalException"/> that says which call it was. Requests are form-encoded, as Stripe's API takes
/// them, and every one asks for the API version the payloads are read in.
/// </summary>
internal sealed partial class StripeApiClient(IHttpClientFactory httpClientFactory, IOptions<StripeOptions> options)
{
    public const string HttpClientName = "stripe";

    /// <summary>Stripe's API, for test mode and live alike: the key picks the mode.</summary>
    public const string BaseAddress = "https://api.stripe.com";

    /// <summary>
    /// The version of Stripe's API every call asks for, in the <c>Stripe-Version</c> header, and the one the reader is
    /// written against. A webhook endpoint's own version is fixed when it is made, so Setup checks it is this one.
    /// </summary>
    public const string ApiVersion = "2026-11-18.endive";

    // Stripe's error reply says what was wrong, but nothing bounds its size, and the message goes wherever the app
    // logs it.
    internal const int MaxReplyInMessage = 2048;

    /// <summary>
    /// How many pages a list reads at most. More than a few pages is not something any of PaySignal's reads expects;
    /// the cap keeps a Stripe that always says "has more" from looping for ever.
    /// </summary>
    internal const int MaxListPages = 10;

    /// <summary>How many objects a list asks Stripe for per page: its maximum.</summary>
    internal const int ListPageSize = 100;

    /// <summary>How long a call waits for Stripe before it gives up.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Reads one object, or a list's first page, and returns the reply.</summary>
    /// <param name="pathAndQuery">The path under the API's base address, with its query string.</param>
    /// <param name="operation">What the call is for, in words, for the error message.</param>
    /// <param name="permission">
    /// What a restricted key needs for the call, as the Dashboard names it, such as <c>Checkout Sessions: Read</c>.
    /// Named in the error when Stripe answers 403, which it does for a restricted key that lacks it.
    /// </param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="PaySignalException">Stripe is not configured, refused the call, or sent a reply that is not JSON.</exception>
    public async Task<JsonElement> GetAsync(string pathAndQuery, string operation, string permission, CancellationToken cancellationToken) =>
        await SendAsync(HttpMethod.Get, pathAndQuery, form: null, operation, permission, notFoundIsAnswer: false, cancellationToken)
            .ConfigureAwait(false)
        ?? default;

    /// <summary>
    /// Reads one object, or null when Stripe answers 404: it has no such object in the key's mode. Any other refusal
    /// throws, as <see cref="GetAsync"/> does.
    /// </summary>
    public Task<JsonElement?> FindAsync(string pathAndQuery, string operation, string permission, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, pathAndQuery, form: null, operation, permission, notFoundIsAnswer: true, cancellationToken);

    /// <summary>Creates or changes an object, and returns it.</summary>
    /// <param name="path">The path under the API's base address.</param>
    /// <param name="form">The parameters, in Stripe's form encoding: <c>metadata[subject]</c> and the like.</param>
    /// <param name="operation">What the call is for, in words, for the error message.</param>
    /// <param name="permission">What a restricted key needs for the call, named in the error on a 403.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="PaySignalException">Stripe is not configured, refused the call, or sent a reply that is not JSON.</exception>
    public async Task<JsonElement> PostAsync(
        string path, IReadOnlyList<KeyValuePair<string, string>> form, string operation, string permission, CancellationToken cancellationToken) =>
        await SendAsync(HttpMethod.Post, path, form, operation, permission, notFoundIsAnswer: false, cancellationToken).ConfigureAwait(false)
        ?? default;

    /// <summary>Deletes an object, or cancels it where Stripe's API cancels by deleting, and returns it.</summary>
    public async Task<JsonElement> DeleteAsync(string path, string operation, string permission, CancellationToken cancellationToken) =>
        await SendAsync(HttpMethod.Delete, path, form: null, operation, permission, notFoundIsAnswer: false, cancellationToken)
            .ConfigureAwait(false)
        ?? default;

    /// <summary>
    /// The objects of a list endpoint, page by page, up to <see cref="MaxListPages"/> pages, newest first. Pages by the
    /// last id seen (<c>starting_after</c>), as Stripe's lists do.
    /// </summary>
    /// <param name="path">The list's path, with no query string.</param>
    /// <param name="query">
    /// The list's filters, such as <c>types[]</c> or <c>created[gte]</c>, written as Stripe names them. Values are
    /// escaped; a parameter may repeat.
    /// </param>
    /// <param name="operation">What the call is for, in words, for the error message.</param>
    /// <param name="permission">What a restricted key needs for the call, named in the error on a 403.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>
    /// The objects read, and whether Stripe still had more when the cap was reached. A caller that draws a conclusion
    /// from what is missing from the list checks that first.
    /// </returns>
    /// <exception cref="PaySignalException">Stripe is not configured, refused a call, or sent a reply that is not JSON.</exception>
    public async Task<StripeList> ListAsync(
        string path, IReadOnlyList<KeyValuePair<string, string>> query, string operation, string permission, CancellationToken cancellationToken)
    {
        var filters = string.Concat(query.Select(pair => $"&{pair.Key}={Uri.EscapeDataString(pair.Value)}"));
        var items = new List<JsonElement>();
        string? after = null;

        for (var page = 0; page < MaxListPages; page++)
        {
            var pageQuery = after is null
                ? $"?limit={ListPageSize}{filters}"
                : $"?limit={ListPageSize}&starting_after={Uri.EscapeDataString(after)}{filters}";
            var reply = await GetAsync(path + pageQuery, operation, permission, cancellationToken).ConfigureAwait(false);

            if (reply.ValueKind != JsonValueKind.Object
                || !reply.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Array)
            {
                throw new PaySignalException($"Stripe's reply to {operation} had no list in it.");
            }

            items.AddRange(data.EnumerateArray());

            if (!reply.IsTrue("has_more"))
                return new StripeList(items, Truncated: false);

            after = items.Count > 0 ? items[^1].TextOf("id") : null;
            if (after is null)
                return new StripeList(items, Truncated: true);   // More, with nothing to ask for it by.
        }

        return new StripeList(items, Truncated: true);
    }

    /// <summary>
    /// The whole reply, parsed and detached from its document, or null for a 404 when <paramref name="notFoundIsAnswer"/>
    /// is set.
    /// </summary>
    private async Task<JsonElement?> SendAsync(
        HttpMethod method,
        string pathAndQuery,
        IReadOnlyList<KeyValuePair<string, string>>? form,
        string operation,
        string permission,
        bool notFoundIsAnswer,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.SecretKey))
            throw new PaySignalException($"Stripe is not configured: the SecretKey setting is empty, so it cannot {operation}.");

        var client = httpClientFactory.CreateClient(HttpClientName);

        using var request = new HttpRequestMessage(method, pathAndQuery);
        if (form is not null)
            request.Content = new FormUrlEncodedContent(form);

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var reply = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (notFoundIsAnswer && response.StatusCode == HttpStatusCode.NotFound)
            return null;

        if (!response.IsSuccessStatusCode)
        {
            var hint = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => ", which means the SecretKey is not a valid key, or has been rolled or expired",
                HttpStatusCode.Forbidden => $", which usually means a restricted key lacks the permission for this call ({permission})",
                _ => string.Empty,
            };

            throw new PaySignalException(
                $"Stripe refused to {operation} ({ModeOf(options.Value.SecretKey)} key): "
                + $"{(int)response.StatusCode} {response.StatusCode}{hint} — {Excerpt(reply)}");
        }

        try
        {
            using var document = JsonDocument.Parse(reply);
            return document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            throw new PaySignalException($"Stripe's reply to {operation} was not JSON.", exception);
        }
    }

    /// <summary>
    /// The reply as it is, without any key it quotes, or its start when it runs past <see cref="MaxReplyInMessage"/>.
    /// Stripe repeats a key it refuses in its message, and the message goes wherever the app logs it.
    /// </summary>
    internal static string Excerpt(string reply)
    {
        reply = KeyPattern().Replace(reply, match => $"{match.Groups["kind"].Value}_…");
        if (reply.Length <= MaxReplyInMessage)
            return reply;

        // Never half a surrogate pair, which would print as a broken character.
        var cut = char.IsHighSurrogate(reply[MaxReplyInMessage - 1]) ? MaxReplyInMessage - 1 : MaxReplyInMessage;
        return $"{reply[..cut]}… (cut at {cut} of {reply.Length} characters)";
    }

    /// <summary>
    /// Which mode a key is for, in words: <c>test</c> for <c>sk_test_…</c> and <c>rk_test_…</c>, <c>live</c> for the
    /// <c>_live_</c> ones. Reads the key, and never repeats any of it.
    /// </summary>
    internal static string ModeOf(string? secretKey) =>
        secretKey is null ? "no"
        : secretKey.Contains("_test_", StringComparison.Ordinal) ? "a test-mode"
        : secretKey.Contains("_live_", StringComparison.Ordinal) ? "a live"
        : "an unrecognised";

    [GeneratedRegex(@"(?<kind>sk|rk|pk|whsec)_[A-Za-z0-9_*]{8,}")]
    private static partial Regex KeyPattern();
}
