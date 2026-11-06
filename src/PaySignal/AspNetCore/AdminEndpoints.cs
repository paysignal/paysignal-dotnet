using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaySignal.Log;
using PaySignal.Pulse;
using PaySignal.Reconciliation;
using PaySignal.Setup;
using PaySignal.TestEvents;

namespace PaySignal.AspNetCore;

/// <summary>
/// The admin area <see cref="PaySignalAdminExtensions.AddAdmin"/> turns on: a page served from embedded
/// resources and a small JSON API behind it, under <c>{prefix}/admin</c>. Mapped by MapPaySignal.
/// </summary>
internal static class AdminEndpoints
{
    // The names the csproj's EmbeddedResource LogicalName gives the files: forward slashes, not the
    // dot-mangled default MSBuild would derive from the folder path.
    private const string ResourceRoot = "paysignal-admin/";

    // Fixed, like every list in the area: the page offers next and previous, not a size.
    private const int DeliveriesPageSize = 25;

    // The longest id a filter or cursor may carry; longer is not an id any provider or app hands out.
    private const int MaxQueryValueLength = 200;

    /// <summary>
    /// The header the admin page sends on every call that changes something. A page on another origin
    /// cannot send a custom header without the browser asking this app first (a CORS preflight), so a
    /// forged form post or a plain cross-site fetch never carries it. <c>Sec-Fetch-Site</c> would not do:
    /// browsers send it only to secure origins, so an app served over plain http would get no protection.
    /// </summary>
    internal const string AdminHeader = "X-PaySignal-Admin";

    private static readonly Assembly ResourceAssembly = typeof(AdminEndpoints).Assembly;

    // The page's own contract, not the app's: an app that set PascalCase names or numeric enums for its
    // own API must not change what this page reads.
    private static readonly JsonSerializerOptions AdminJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    // Stamped into every asset URL the page carries, so the URL changes with each release and the
    // assets can be cached for a year. Never used to look an asset up.
    internal static readonly string AdminVersion = ShortenGitSha(
        ResourceAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0");

    /// <summary>
    /// A build from a git checkout, packed or not, has the SDK append the full 40-character commit
    /// hash to its version after a "+". Shortened to git's short length: still unique enough to bust a
    /// cache, and it reads as a version rather than a wall of hex.
    /// </summary>
    internal static string ShortenGitSha(string version)
    {
        var plus = version.IndexOf('+');
        return plus < 0 || version.Length - plus - 1 <= 8 ? version : version[..(plus + 9)];
    }

    /// <summary>Maps the area when AddAdmin was called with AllowAccess; otherwise maps nothing.</summary>
    /// <param name="endpoints">The app's endpoint route builder.</param>
    /// <param name="prefix">MapPaySignal's prefix, already trimmed of slashes.</param>
    public static void Map(IEndpointRouteBuilder endpoints, string prefix)
    {
        var admin = endpoints.ServiceProvider.GetService<AdminOptions>();
        if (admin is null)
            return; // AddAdmin was never called: no area wanted, nothing to say.

        var root = prefix.Length == 0 ? "/admin" : $"/{prefix}/admin";

        if (admin.AccessCheck is null)
        {
            endpoints.ServiceProvider.GetRequiredService<ILoggerFactory>()
                .CreateLogger("PaySignal.Admin")
                .LogWarning("AddAdmin was called without AllowAccess(...), so the admin area at {Root} is not mapped.", root);
            return;
        }

        // Read once, with everything fixed by now filled in. The app's path base is not: it is the
        // request's, so the page's base and its link back to the app are filled in on each request.
        var page = RenderPage(admin);
        var accessCheck = admin.AccessCheck;

        // Anonymous so an app-wide fallback policy cannot refuse the page before it loads, or answer the
        // API before AllowAccess is asked. It does not stop authentication: the predicate still sees the
        // app's user. The page itself is safe to serve to anyone — it is code with no data.
        var area = endpoints.MapGroup(root)
            .AddEndpointFilter(SecurityHeadersFilterAsync)
            .AllowAnonymous();

        // The same page for every path below the root, so a deep link survives a reload. Never cached:
        // it carries the version the asset URLs are keyed on, and a stale copy would point at assets a
        // newer release has replaced.
        area.MapGet("", (HttpRequest request) => PageResult(page, request, root)).AddEndpointFilter(NoStoreFilterAsync);
        area.MapGet("{**path}", (HttpRequest request) => PageResult(page, request, root)).AddEndpointFilter(NoStoreFilterAsync);

        // The literal "assets" segment outranks the catch-all above, whatever the order they are
        // declared in. {version} only makes the URL change per release; nothing reads it.
        area.MapGet("assets/{version}/{**path}", (string path) => ServeAsset(path))
            .AddEndpointFilter(LongLivedCacheFilterAsync);

        var api = area.MapGroup("api")
            .AddEndpointFilter(NoStoreFilterAsync)
            .AddEndpointFilter((context, next) => AuthorizeAsync(context, next, accessCheck));

        api.MapGet("self", GetSelf);
        api.MapGet("deliveries", (HttpContext context, CancellationToken cancellationToken) =>
            ListDeliveriesAsync(context, admin.LinkUrls, cancellationToken));
        api.MapGet("setup", (HttpContext context, CancellationToken cancellationToken) =>
            CheckSetupAsync(context, prefix, cancellationToken));
        api.MapGet("reconciliation", (HttpContext context, CancellationToken cancellationToken) =>
            CheckReconciliationAsync(context, prefix, cancellationToken));
        api.MapGet("pulse", (HttpContext context, CancellationToken cancellationToken) =>
            GetPulseAsync(context, cancellationToken));
        api.MapGet("test-events", (HttpContext context) => ListTestEventsAsync(context));
        api.MapPost("test-events", (HttpContext context, CancellationToken cancellationToken) =>
                SendTestEventAsync(context, prefix, cancellationToken))
            .AddEndpointFilter(RequireAdminCallFilterAsync);
    }

    // ── Page and assets ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The embedded page with the placeholders that are the same on every request filled in. The version
    /// goes in twice: URL-escaped in the asset paths, and plain in the element's version attribute, which
    /// is shown to a person — the escaped form would show a git build's "+" as "%2B". Everything that
    /// lands in an attribute is HTML-encoded.
    /// </summary>
    private static string? RenderPage(AdminOptions admin)
    {
        using var stream = ResourceAssembly.GetManifestResourceStream(ResourceRoot + "index.html");
        if (stream is null)
            return null;

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd()
            .Replace("%ADMIN_VERSION%", Uri.EscapeDataString(AdminVersion))
            .Replace("%ADMIN_VERSION_PLAIN%", WebUtility.HtmlEncode(AdminVersion))
            .Replace("%ADMIN_TOKEN_URL%", WebUtility.HtmlEncode(admin.TokenUrl ?? string.Empty))
            .Replace("%ADMIN_TOKEN_FIELD%", WebUtility.HtmlEncode(admin.TokenField));
    }

    /// <summary>
    /// The page for one request: its base is the area's root under the request's path base, as an app
    /// behind <c>UsePathBase</c> serves it, and so is its link back to the app. The page resolves every
    /// API and asset URL against that base.
    /// </summary>
    private static IResult PageResult(string? page, HttpRequest request, string root)
    {
        if (page is null)
            return Results.NotFound();

        var pathBase = request.PathBase.ToUriComponent();
        var html = page
            .Replace("%ADMIN_BASE%", WebUtility.HtmlEncode(pathBase + root + "/"))
            .Replace("%ADMIN_APP_ROOT%", WebUtility.HtmlEncode(pathBase + "/"));
        return Results.Content(html, "text/html; charset=utf-8");
    }

    private static IResult ServeAsset(string path)
    {
        // A lookup in the fixed, compiled-in resource set rather than the file system: an unknown or
        // crafted name simply misses, so path traversal is not a concern.
        var stream = ResourceAssembly.GetManifestResourceStream(ResourceRoot + "assets/" + path);
        if (stream is null)
            return Results.NotFound();

        var contentType = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".js" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".ico" => "image/x-icon",
            _ => "application/octet-stream",
        };
        return Results.Stream(stream, contentType);
    }

    // ── API ──────────────────────────────────────────────────────────────────────────────────────────

    private static IResult GetSelf(HttpContext context)
    {
        var user = context.User;

        // The claim names depend on how the app maps inbound claims: a JWT's short names, or the long
        // URIs ASP.NET maps them to by default.
        return Results.Json(
            new
            {
                email = user.FindFirst("email")?.Value ?? user.FindFirst(ClaimTypes.Email)?.Value,
                name = user.FindFirst("name")?.Value ?? user.Identity?.Name,
            },
            AdminJson);
    }

    /// <summary>
    /// One page of the delivery log, newest first, narrowed by at most one filter: <c>linkType</c> (with
    /// <c>linkId</c> or without), <c>event</c>, <c>transaction</c>, <c>subscription</c> or <c>customer</c>,
    /// each of those four with <c>provider</c> or without, or <c>provider</c> alone. Each link carries the
    /// app's page for it, when <see cref="AdminOptions.LinkTo"/> named one.
    /// </summary>
    private static async Task<IResult> ListDeliveriesAsync(
        HttpContext context, IReadOnlyDictionary<string, string> linkUrls, CancellationToken cancellationToken)
    {
        var reader = context.RequestServices.GetService<IWebhookLogReader>();
        if (reader is null)
            return Status("log_off", StatusCodes.Status404NotFound);

        var query = context.Request.Query;
        var providers = context.RequestServices.GetRequiredService<ProviderResolver>();
        if (!TryReadFilter(query, providers, out var filter))
            return Status("bad_filter", StatusCodes.Status400BadRequest);

        var cursor = ValueOf(query, "cursor");
        if (cursor is { Length: > MaxQueryValueLength })
            return Status("bad_cursor", StatusCodes.Status400BadRequest);

        DeliveryPage page;
        try
        {
            page = await reader.ListAsync(filter, cursor, DeliveriesPageSize, cancellationToken);
        }
        catch (FormatException)
        {
            return Status("bad_cursor", StatusCodes.Status400BadRequest);
        }

        return Results.Json(
            new
            {
                entries = page.Entries.Select(entry => new
                {
                    entry.Id,
                    entry.Provider,
                    entry.ReceivedAt,
                    entry.Outcome,
                    entry.EventId,
                    entry.EventType,
                    entry.OccurredAt,
                    entry.Rejection,
                    entry.Signal,
                    entry.Refs,
                    entry.Detail,
                    entry.Handlers,
                    links = entry.Links.Select(link => new
                    {
                        link.Type,
                        link.Id,
                        url = linkUrls.TryGetValue(link.Type, out var url)
                            ? url.Replace("{id}", Uri.EscapeDataString(link.Id), StringComparison.Ordinal)
                            : null,
                    }),
                }),
                next = page.NextCursor,
            },
            AdminJson);
    }

    /// <summary>
    /// Every registered provider's setup check, run live against the provider's account on each call: the
    /// page asks only when it is opened or told to check again, so nothing is cached.
    /// </summary>
    private static async Task<IResult> CheckSetupAsync(HttpContext context, string prefix, CancellationToken cancellationToken)
    {
        var request = context.Request;
        var reports = new List<SetupReport>();

        foreach (var check in context.RequestServices.GetServices<IProviderSetupCheck>())
        {
            var webhookPath = WebhookPathOf(request, prefix, check.Provider);
            reports.Add(await check.CheckAsync(new SetupCheckContext(webhookPath, request.Host.Host), cancellationToken));
        }

        return Results.Json(new { providers = reports }, AdminJson);
    }

    /// <summary>
    /// Every registered provider's reconciliation check, run live on each call. Without a log there is
    /// nothing to reconcile against, so this answers the same as Deliveries when the log is off.
    /// </summary>
    private static async Task<IResult> CheckReconciliationAsync(HttpContext context, string prefix, CancellationToken cancellationToken)
    {
        var reader = context.RequestServices.GetService<IWebhookLogReader>();
        if (reader is null)
            return Status("log_off", StatusCodes.Status404NotFound);

        var request = context.Request;
        var reports = new List<ReconciliationReport>();

        foreach (var check in context.RequestServices.GetServices<IProviderReconciliationCheck>())
        {
            var webhookPath = WebhookPathOf(request, prefix, check.Provider);
            reports.Add(await check.CheckAsync(new SetupCheckContext(webhookPath, request.Host.Host), reader, cancellationToken));
        }

        return Results.Json(new { providers = reports }, AdminJson);
    }

    /// <summary>Counts per day, by outcome and by signal, over the log's last two weeks. No log, no page.</summary>
    private static async Task<IResult> GetPulseAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var reader = context.RequestServices.GetService<IWebhookLogReader>();
        if (reader is null)
            return Status("log_off", StatusCodes.Status404NotFound);

        var time = context.RequestServices.GetRequiredService<TimeProvider>();
        var report = await PulseCalculator.ComputeAsync(reader, time, cancellationToken);
        return Results.Json(report, AdminJson);
    }

    /// <summary>Which providers can simulate an event, and which ones — for the Send test event form.</summary>
    private static IResult ListTestEventsAsync(HttpContext context)
    {
        var providers = context.RequestServices.GetServices<IProviderTestEventSender>()
            .Select(sender => new { provider = sender.Provider, eventTypes = sender.EventTypes })
            .ToList();
        return Results.Json(new { providers }, AdminJson);
    }

    /// <summary>Fires one simulated event at this app's destination and waits briefly for the provider's own verdict on it.</summary>
    private static async Task<IResult> SendTestEventAsync(HttpContext context, string prefix, CancellationToken cancellationToken)
    {
        // Checked rather than left to ReadFromJsonAsync, which throws on any other type and so answers 500.
        if (!context.Request.HasJsonContentType())
            return Status("json_required", StatusCodes.Status415UnsupportedMediaType);

        TestEventRequest? body;
        try
        {
            body = await context.Request.ReadFromJsonAsync<TestEventRequest>(AdminJson, cancellationToken);
        }
        catch (JsonException)
        {
            return Status("bad_request", StatusCodes.Status400BadRequest);
        }

        if (body is null || string.IsNullOrWhiteSpace(body.Provider) || string.IsNullOrWhiteSpace(body.EventType))
            return Status("bad_request", StatusCodes.Status400BadRequest);

        var sender = context.RequestServices.GetServices<IProviderTestEventSender>()
            .FirstOrDefault(candidate => candidate.Provider == body.Provider);
        if (sender is null)
            return Status("unknown_provider", StatusCodes.Status404NotFound);

        if (!sender.EventTypes.Contains(body.EventType, StringComparer.Ordinal))
            return Status("bad_event_type", StatusCodes.Status400BadRequest);

        var request = context.Request;
        var webhookPath = WebhookPathOf(request, prefix, sender.Provider);
        var result = await sender.SendAsync(new SetupCheckContext(webhookPath, request.Host.Host), body.EventType, cancellationToken);

        return Results.Json(
            new { ok = result.Ok, detail = result.Detail, eventId = result.EventId, deliveryStatus = result.DeliveryStatus },
            AdminJson);
    }

    private sealed record TestEventRequest(string? Provider, string? EventType);

    /// <summary>The path the webhook route answers at, as MapPaySignal mapped it under the app's path base.</summary>
    private static string WebhookPathOf(HttpRequest request, string prefix, string provider) =>
        $"{request.PathBase}{(prefix.Length == 0 ? string.Empty : "/" + prefix)}/webhook/{provider}";

    /// <summary>
    /// The filter the query names, or <see cref="DeliveryFilter.All"/> when it names none. An id is the
    /// provider's own, so it goes with <c>provider</c>, or without it, with the provider a call would use (the
    /// configured default, or the only one registered); <c>provider</c> alone lists that provider's
    /// deliveries. False when it names more than one filter (each is its own key in the store, so they do not
    /// combine), a link id without its type, a provider with a link (a link names the app's record, not a
    /// provider's), an id with no provider to read it under, or a value no provider or app would hand out.
    /// </summary>
    private static bool TryReadFilter(IQueryCollection query, ProviderResolver providers, out DeliveryFilter filter)
    {
        filter = DeliveryFilter.All;

        var provider = ValueOf(query, "provider");
        var linkType = ValueOf(query, "linkType");
        var linkId = ValueOf(query, "linkId");
        var byId = new (string? Value, Func<string, string, DeliveryFilter> Make)[]
        {
            (ValueOf(query, "event"), DeliveryFilter.ByEvent),
            (ValueOf(query, "transaction"), DeliveryFilter.ByTransaction),
            (ValueOf(query, "subscription"), DeliveryFilter.BySubscription),
            (ValueOf(query, "customer"), DeliveryFilter.ByCustomer),
        };

        var named = byId.Where(pair => pair.Value is not null).ToList();
        if (named.Count + (linkType is null ? 0 : 1) > 1 || (linkId is not null && linkType is null))
            return false;

        if (linkType is not null)
        {
            if (provider is not null || !DeliveryLink.IsValidType(linkType) || (linkId is not null && !DeliveryLink.IsValidId(linkId)))
                return false;

            filter = DeliveryFilter.ByLink(linkType, linkId);
            return true;
        }

        if (provider is not null && !IsPlainValue(provider))
            return false;

        // The name as the log holds it, whatever its case in the address. An unregistered one is kept as it
        // is: deliveries addressed to it are logged under it.
        var providerName = provider is null ? null : providers.Find(provider)?.Name ?? provider;

        if (named.Count == 0)
        {
            if (providerName is not null)
                filter = DeliveryFilter.ByProvider(providerName);
            return true;
        }

        var value = named[0].Value!;   // Selected above for being non-null.
        if (!IsPlainValue(value))
            return false;

        if (providerName is null)
        {
            try
            {
                providerName = providers.Resolve(null).Name;
            }
            catch (PaySignalException)
            {
                return false;   // None registered, or several and no default: the id is ambiguous.
            }
        }

        filter = named[0].Make(providerName, value);
        return true;
    }

    private static bool IsPlainValue(string value) => value.Length <= MaxQueryValueLength && !value.Any(char.IsControl);

    /// <summary>A query value, or null when it is missing or blank: an emptied filter box means no filter.</summary>
    private static string? ValueOf(IQueryCollection query, string name)
    {
        var value = query[name].ToString().Trim();
        return value.Length == 0 ? null : value;
    }

    private static IResult Status(string status, int statusCode) =>
        Results.Json(new { status }, AdminJson, statusCode: statusCode);

    /// <summary>
    /// The one access decision, AllowAccess, on every API call. A refusal tells the page what to say:
    /// sign in to the app first (401), or this account may not (403).
    /// </summary>
    private static async ValueTask<object?> AuthorizeAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next, Func<HttpContext, ValueTask<bool>> accessCheck)
    {
        var http = context.HttpContext;
        if (await accessCheck(http))
            return await next(context);

        return http.User.Identity?.IsAuthenticated == true
            ? Status("forbidden", StatusCodes.Status403Forbidden)
            : Status("sign_in_required", StatusCodes.Status401Unauthorized);
    }

    /// <summary>
    /// On every call that changes something, after AllowAccess: refuses one without <see cref="AdminHeader"/>,
    /// which only the admin page itself sends.
    /// </summary>
    private static async ValueTask<object?> RequireAdminCallFilterAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!context.HttpContext.Request.Headers.ContainsKey(AdminHeader))
            return Status("admin_header_required", StatusCodes.Status400BadRequest);

        return await next(context);
    }

    // ── Headers ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// On every admin response. An app's own security headers often cover only its static site (the
    /// portal's CloudFront ones do), not a route a library maps, so nothing else would add these.
    /// </summary>
    private static async ValueTask<object?> SecurityHeadersFilterAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var response = context.HttpContext.Response;
        response.OnStarting(() =>
        {
            response.Headers["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Referrer-Policy"] = "no-referrer";
            return Task.CompletedTask;
        });
        return await next(context);
    }

    private static async ValueTask<object?> NoStoreFilterAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var response = context.HttpContext.Response;
        response.OnStarting(() =>
        {
            response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        return await next(context);
    }

    /// <summary>
    /// A year for a versioned asset that was found: its URL changes whenever its content does. A miss is
    /// not cached at all — cached for a year at a CDN, a 404 from a deploy still rolling out would
    /// outlive the file arriving.
    /// </summary>
    private static async ValueTask<object?> LongLivedCacheFilterAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var response = context.HttpContext.Response;
        response.OnStarting(() =>
        {
            response.Headers.CacheControl = response.StatusCode == StatusCodes.Status200OK
                ? "public, max-age=31536000, immutable"
                : "no-store";
            return Task.CompletedTask;
        });
        return await next(context);
    }
}
