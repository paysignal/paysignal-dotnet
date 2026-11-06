using System.Text.Json;
using Microsoft.Extensions.Options;
using PaySignal.Setup;

namespace PaySignal.Paddle;

/// <summary>
/// Checks this app's Paddle settings against the Paddle account: the key and its environment, the webhook
/// secret, the checkout signing key, and every notification destination that points at this app's webhook path — whether it is
/// active, sends real events, is subscribed to the events PaySignal maps, and signs with this app's secret.
/// One read, <c>GET /notification-settings</c>; nothing at Paddle changes.
/// </summary>
internal sealed class PaddleSetupCheck : IProviderSetupCheck
{
    internal const string ListPermission = "notification_setting.read";

    // The payload version PaddleEvents reads.
    private const int ReadApiVersion = 1;

    private readonly PaddleOptions _options;
    private readonly PaddleApiClient _api;

    public PaddleSetupCheck(IHttpClientFactory httpClientFactory, IOptions<PaddleOptions> options)
    {
        _options = options.Value;
        _api = new PaddleApiClient(httpClientFactory, options);
    }

    public string Provider => PaddleEvents.ProviderName;

    public async Task<SetupReport> CheckAsync(SetupCheckContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var settings = new List<SetupFinding>();
        var keySet = !string.IsNullOrWhiteSpace(_options.ApiKey);
        var secretSet = !string.IsNullOrWhiteSpace(_options.WebhookSecret);

        settings.Add(KeyFinding(keySet));
        if (keySet)
            settings.Add(EnvironmentFinding());
        settings.Add(secretSet
            ? new SetupFinding("Webhook secret", SetupStatus.Ok, "WebhookSecret is set. Compared with the destinations' below; never shown.")
            : new SetupFinding("Webhook secret", SetupStatus.Problem, "WebhookSecret is not set, so every delivery is rejected. It is the secret key on the destination in Paddle."));
        settings.Add(SigningKeyFinding());

        if (!keySet)
            return new SetupReport(Provider, settings, []);

        IReadOnlyList<JsonElement> all;
        try
        {
            // An account has a handful of destinations, never the thousands that would reach the cap.
            all = (await _api.ListAsync("/notification-settings", "list the notification destinations", ListPermission, cancellationToken)
                .ConfigureAwait(false)).Items;
        }
        catch (PaySignalException exception)
        {
            settings.Add(new SetupFinding("Destinations", SetupStatus.Problem, exception.Message));
            return new SetupReport(Provider, settings, []);
        }
        catch (HttpRequestException exception)
        {
            settings.Add(new SetupFinding("Destinations", SetupStatus.Problem, $"Could not reach Paddle: {exception.Message}"));
            return new SetupReport(Provider, settings, []);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            settings.Add(new SetupFinding("Destinations", SetupStatus.Problem, "Paddle did not answer in time. Try again shortly."));
            return new SetupReport(Provider, settings, []);
        }

        var urlDestinations = all.Where(d => d.TextOf("type") == "url").ToList();
        var matching = urlDestinations.Where(d => PaddleDestinationMatch.PointsAt(d, context.WebhookPath)).ToList();

        if (matching.Count == 0)
        {
            settings.Add(new SetupFinding(
                "Destinations",
                SetupStatus.Problem,
                $"No notification destination points at {context.WebhookPath}, so Paddle sends this app nothing. "
                + "Add one under Developer tools, Notifications."
                + (urlDestinations.Count > 0 ? " The ones there point at:" : string.Empty))
            {
                Items = urlDestinations.Select(d => d.TextOf("destination") ?? "(no URL)").ToList(),
            });
            return new SetupReport(Provider, settings, []);
        }

        var destinations = matching
            .Select(d => Destination(d, context))
            .OrderByDescending(d => d.UsesThisSecret)
            .ThenByDescending(d => d.AtThisHost)
            .ToList();

        settings.Add(new SetupFinding(
            "Destinations",
            SetupStatus.Ok,
            matching.Count == 1
                ? $"One destination points at {context.WebhookPath}."
                : $"{matching.Count} destinations point at {context.WebhookPath}, one per environment if the account serves several."));

        if (secretSet)
            settings.Add(ThisAppsDestinationFinding(destinations));

        return new SetupReport(Provider, settings, WithSecretFindings(destinations, secretSet));
    }

    // ── This app's settings ──────────────────────────────────────────────────────────────────────────

    private SetupFinding KeyFinding(bool keySet)
    {
        if (!keySet)
        {
            return new SetupFinding(
                "API key", SetupStatus.Problem,
                "ApiKey is not set, so nothing at Paddle can be checked, and checkout cannot start.");
        }

        var kind = _options.ApiKey!.Contains("_sdbx_", StringComparison.Ordinal) ? "a sandbox key"
            : _options.ApiKey.Contains("_live_", StringComparison.Ordinal) ? "a live key"
            : "a key that names no environment (a live key made before May 2025)";
        return new SetupFinding("API key", SetupStatus.Ok, $"ApiKey is set: {kind}.");
    }

    private SetupFinding SigningKeyFinding() => string.IsNullOrWhiteSpace(_options.CheckoutSigningKey)
        ? new SetupFinding(
            "Checkout signing key", SetupStatus.Problem,
            "CheckoutSigningKey is not set, so checkout cannot start, and no purchase raises Purchased. "
            + "Set a long random value of its own, the same on every instance of the app.")
        : new SetupFinding(
            "Checkout signing key", SetupStatus.Ok,
            "CheckoutSigningKey is set. Checkouts are signed with it, and purchases checked against it; never shown.");

    private SetupFinding EnvironmentFinding()
    {
        var host = Uri.TryCreate(_options.ApiUrl, UriKind.Absolute, out var apiUrl) ? apiUrl.Host : _options.ApiUrl;
        var mismatch = PaddleApiClient.EnvironmentMismatch(_options.ApiKey, host);

        var environment = host.StartsWith("sandbox-", StringComparison.OrdinalIgnoreCase) ? "the sandbox" : "live";
        return mismatch is null
            ? new SetupFinding("Environment", SetupStatus.Ok, $"ApiUrl calls {host}: {environment}.")
            : new SetupFinding("Environment", SetupStatus.Problem, $"{char.ToUpperInvariant(mismatch[0])}{mismatch[1..]}: every call is refused.");
    }

    private static SetupFinding ThisAppsDestinationFinding(IReadOnlyList<SetupDestination> destinations)
    {
        var mine = destinations.Where(d => d.UsesThisSecret).ToList();

        return mine.Count switch
        {
            0 => new SetupFinding(
                "This app's destination", SetupStatus.Problem,
                "None of them signs with this app's WebhookSecret, so every delivery from them is rejected as a mismatch. "
                + "Copy the secret key of this environment's destination into WebhookSecret."),
            1 when !mine[0].Findings.Any(f => f.Status == SetupStatus.Problem) => new SetupFinding(
                "This app's destination", SetupStatus.Ok, $"“{mine[0].Name}” signs with this app's WebhookSecret."),
            1 => new SetupFinding(
                "This app's destination", SetupStatus.Problem, $"“{mine[0].Name}” signs with this app's WebhookSecret, but has problems of its own below."),
            _ => new SetupFinding(
                "This app's destination", SetupStatus.Warning,
                $"{mine.Count} destinations sign with this app's WebhookSecret; Paddle sends each event once to each."),
        };
    }

    // ── A destination ────────────────────────────────────────────────────────────────────────────────

    private SetupDestination Destination(JsonElement destination, SetupCheckContext context)
    {
        var url = destination.TextOf("destination") ?? string.Empty;
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : null;

        var findings = new List<SetupFinding>
        {
            destination.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.False
                ? new SetupFinding("Active", SetupStatus.Problem, "Inactive: Paddle sends it nothing until it is switched back on.")
                : new SetupFinding("Active", SetupStatus.Ok, "Active."),
            TrafficFinding(destination.TextOf("traffic_source")),
        };
        findings.AddRange(EventFindings(destination));
        findings.Add(VersionFinding(destination));

        return new SetupDestination(
            destination.TextOf("id") ?? string.Empty,
            destination.TextOf("description") ?? "(unnamed)",
            url,
            UsesThisSecret: PaddleDestinationMatch.SignsWith(destination, _options.WebhookSecret),
            AtThisHost: host is not null && context.RequestHost is not null
                && string.Equals(host, context.RequestHost, StringComparison.OrdinalIgnoreCase),
            findings);
    }

    private static SetupFinding TrafficFinding(string? trafficSource) => trafficSource switch
    {
        "platform" => new SetupFinding("Traffic", SetupStatus.Ok, "Real events."),
        "all" => new SetupFinding("Traffic", SetupStatus.Ok, "Real and simulated events."),
        "simulation" => new SetupFinding(
            "Traffic", SetupStatus.Problem,
            "Simulated events only: real payments are never sent here. Set it to receive platform events."),
        null => new SetupFinding("Traffic", SetupStatus.Warning, "Paddle gave no traffic source for it."),
        _ => new SetupFinding("Traffic", SetupStatus.Warning, $"Paddle names its traffic source “{trafficSource}”, which PaySignal does not know."),
    };

    private static IEnumerable<SetupFinding> EventFindings(JsonElement destination)
    {
        var subscribed = destination.TryGetProperty("subscribed_events", out var events) && events.ValueKind == JsonValueKind.Array
            ? events.EnumerateArray().Select(e => e.TextOf("name")).OfType<string>().ToHashSet(StringComparer.Ordinal)
            : [];

        var missing = PaddleEvents.MappedEvents.Where(name => !subscribed.Contains(name)).ToList();
        yield return missing.Count == 0
            ? new SetupFinding("Events", SetupStatus.Ok, $"Subscribed to all {PaddleEvents.MappedEvents.Count} events PaySignal maps.")
            : new SetupFinding(
                "Events", SetupStatus.Problem,
                $"Not subscribed to {missing.Count} of the {PaddleEvents.MappedEvents.Count} events PaySignal maps. Paddle never sends them, so what they report never reaches the app:")
            {
                Items = missing,
            };

        var extra = subscribed.Except(PaddleEvents.MappedEvents).Order(StringComparer.Ordinal).ToList();
        if (extra.Count > 0)
        {
            yield return new SetupFinding(
                "Other events", SetupStatus.Info,
                $"Also subscribed to {extra.Count} event{(extra.Count == 1 ? string.Empty : "s")} PaySignal does not map. "
                + "Each is acknowledged and logged as ignored; unsubscribing quietens the log:")
            {
                Items = extra,
            };
        }
    }

    private static SetupFinding VersionFinding(JsonElement destination)
    {
        var version = destination.TryGetProperty("api_version", out var value) && value.TryGetInt32(out var number) ? number : (int?)null;

        return version == ReadApiVersion
            ? new SetupFinding("API version", SetupStatus.Ok, $"Sends version {ReadApiVersion} payloads, the ones PaySignal reads.")
            : new SetupFinding(
                "API version", SetupStatus.Warning,
                $"Sends version {version?.ToString() ?? "(unknown)"} payloads; PaySignal reads version {ReadApiVersion}.");
    }

    /// <summary>
    /// Adds each destination's secret finding, which depends on the others: a secret that is not this app's
    /// is expected on another environment's destination, and is a problem only when no destination has it.
    /// </summary>
    private static List<SetupDestination> WithSecretFindings(IReadOnlyList<SetupDestination> destinations, bool secretSet)
    {
        var anyMine = destinations.Any(d => d.UsesThisSecret);

        return destinations.Select(d =>
        {
            var finding = d.UsesThisSecret
                ? new SetupFinding("Secret", SetupStatus.Ok, "Signs with this app's WebhookSecret.")
                : !secretSet
                    ? new SetupFinding("Secret", SetupStatus.Problem, "Cannot match: this app has no WebhookSecret.")
                    : anyMine
                        ? new SetupFinding("Secret", SetupStatus.Info, "Signs with another secret: a destination for another deployment, whose deliveries this app would reject.")
                        : new SetupFinding("Secret", SetupStatus.Problem, "Does not sign with this app's WebhookSecret: its deliveries are rejected as a mismatch.");

            return d with { Findings = [.. d.Findings, finding] };
        }).ToList();
    }
}
