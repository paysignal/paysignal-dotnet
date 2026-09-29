using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.Log;

namespace PaySignal.AspNetCore;

/// <summary>
/// Configures the admin area that <see cref="PaySignalAdminExtensions.AddAdmin"/> turns on. Nothing is
/// mapped until <see cref="AllowAccess"/> is called: an app opts in by naming who may see it.
/// </summary>
public sealed class AdminOptions
{
    private readonly Dictionary<string, string> _linkUrls = new(StringComparer.Ordinal);

    internal Func<HttpContext, ValueTask<bool>>? AccessCheck { get; private set; }

    internal string? TokenUrl { get; private set; }

    internal string TokenField { get; private set; } = "accessToken";

    internal Action<IServiceCollection>? LogRegistration { get; private set; }

    internal IReadOnlyDictionary<string, string> LinkUrls => _linkUrls;

    /// <summary>
    /// The predicate that decides who may see the admin area. It runs on every admin API call and sees
    /// <see cref="HttpContext.User"/> as the app's own authentication set it: PaySignal keeps no session
    /// or signing key of its own and reads no token itself.
    /// </summary>
    /// <param name="check">Returns true to let the request through.</param>
    /// <returns>The same options, for chaining.</returns>
    public AdminOptions AllowAccess(Func<HttpContext, ValueTask<bool>> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        AccessCheck = check;
        return this;
    }

    /// <summary>
    /// For an app that keeps its access token in the browser's memory rather than a cookie. The admin
    /// page is a new tab with nothing in memory, so on load it POSTs to <paramref name="url"/> with its
    /// cookies, keeps the token from the answer, and sends it as a bearer token on its own calls — the
    /// app's authentication then reads it as on any other route. An app that signs in with cookies
    /// leaves this out: the cookies reach the admin API on their own.
    /// </summary>
    /// <param name="url">A path on the app's own origin, such as <c>/authstack/refresh</c>.</param>
    /// <param name="field">The field of the JSON answer that holds the token.</param>
    /// <returns>The same options, for chaining.</returns>
    /// <exception cref="ArgumentException">The URL is not a path on the app's own origin.</exception>
    public AdminOptions TokenFrom(string url, string field = "accessToken")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);

        // Only a path on this origin: the answer is trusted as the signed-in user's token, and the
        // page's own content security policy would refuse any other origin at run time anyway.
        if (!IsPathOnThisOrigin(url))
        {
            throw new ArgumentException(
                $"TokenFrom takes a path on the app's own origin, such as /authstack/refresh, not '{url}'.", nameof(url));
        }

        TokenUrl = url;
        TokenField = field;
        return this;
    }

    /// <summary>
    /// Keeps the delivery log in a store: one entry per webhook delivery attempt, which the Deliveries page
    /// lists. Without a store the area still opens, and the log is off. Stores ship as their own packages,
    /// such as <c>UseDynamoDb</c> from PaySignal.DynamoDb; an app can also supply its own.
    /// </summary>
    /// <typeparam name="TLog">The store. Registered as a singleton, and as both its write and read side.</typeparam>
    /// <param name="factory">Makes the store from the app's services.</param>
    /// <returns>The same options, for chaining.</returns>
    public AdminOptions UseLog<TLog>(Func<IServiceProvider, TLog> factory)
        where TLog : class, IWebhookLog, IWebhookLogReader
    {
        ArgumentNullException.ThrowIfNull(factory);

        LogRegistration = services =>
        {
            services.AddSingleton(factory);
            services.AddSingleton<IWebhookLog>(provider => provider.GetRequiredService<TLog>());
            services.AddSingleton<IWebhookLogReader>(provider => provider.GetRequiredService<TLog>());
        };
        return this;
    }

    /// <summary>
    /// Keeps the delivery log in the process's memory: for tests and for trying the area out. It is lost
    /// on every restart and not shared between instances, so a deployed app uses a real store.
    /// </summary>
    /// <returns>The same options, for chaining.</returns>
    public AdminOptions UseInMemoryLog() => UseLog(_ => new InMemoryWebhookLog());

    /// <summary>
    /// Where the admin area opens the app's own page for a linked record: a path on the app's own origin
    /// with <c>{id}</c> where the record's id goes, as in <c>LinkTo("license", "/admin/licenses/{id}")</c>.
    /// A link of a type with no page still shows, and still filters the log; it just opens nothing.
    /// </summary>
    /// <param name="type">The link type, as handlers pass it to <see cref="IWebhookDelivery.Link"/>.</param>
    /// <param name="url">The page's path, with <c>{id}</c> in it.</param>
    /// <returns>The same options, for chaining.</returns>
    /// <exception cref="ArgumentException">
    /// The type is not a link type, or the URL is not a path on the app's own origin with <c>{id}</c> in it.
    /// </exception>
    public AdminOptions LinkTo(string type, string url)
    {
        DeliveryLink.ValidateType(type, nameof(type));
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        if (!IsPathOnThisOrigin(url) || !url.Contains("{id}", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"LinkTo takes a path on the app's own origin with {{id}} in it, such as /admin/licenses/{{id}}, not '{url}'.",
                nameof(url));
        }

        _linkUrls[type] = url;
        return this;
    }

    /// <summary>A path on the app's own origin. "//host" and "/\host" are other origins to a browser, despite the leading slash.</summary>
    private static bool IsPathOnThisOrigin(string url) =>
        url.StartsWith('/')
        && !url.StartsWith("//", StringComparison.Ordinal)
        && !url.StartsWith("/\\", StringComparison.Ordinal);
}
