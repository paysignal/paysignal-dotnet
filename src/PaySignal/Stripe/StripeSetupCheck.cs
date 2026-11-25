using System.Text.Json;
using Microsoft.Extensions.Options;
using PaySignal.Setup;

namespace PaySignal.Stripe;

/// <summary>
/// Checks this app's Stripe settings against the Stripe account: the key and its mode, the webhook secret, the
/// checkout signing key, and every webhook endpoint that points at this app's webhook path — whether it is enabled, in
/// the key's mode, subscribed to the events PaySignal maps, and on the API version PaySignal reads. One read,
/// <c>GET /v1/webhook_endpoints</c>; nothing at Stripe changes.
/// </summary>
/// <remarks>
/// The webhook secret can't be compared with the endpoints': Stripe shows an endpoint's signing secret only when the
/// endpoint is made. A wrong one shows as mismatch rejections in Deliveries.
/// </remarks>
internal sealed class StripeSetupCheck : IProviderSetupCheck
{
    private readonly StripeOptions _options;
    private readonly StripeApiClient _api;

    public StripeSetupCheck(IHttpClientFactory httpClientFactory, IOptions<StripeOptions> options)
    {
        _options = options.Value;
        _api = new StripeApiClient(httpClientFactory, options);
    }

    public string Provider => StripeEvents.ProviderName;

    public async Task<SetupReport> CheckAsync(SetupCheckContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var settings = new List<SetupFinding>();
        var keySet = !string.IsNullOrWhiteSpace(_options.SecretKey);

        settings.Add(KeyFinding(keySet));
        settings.Add(SecretFinding());
        settings.Add(SigningKeyFinding());

        if (!keySet)
            return new SetupReport(Provider, settings, []);

        IReadOnlyList<JsonElement> all;
        try
        {
            all = await StripeEndpoints.ListAsync(_api, cancellationToken).ConfigureAwait(false);
        }
        catch (PaySignalException exception)
        {
            settings.Add(new SetupFinding("Endpoints", SetupStatus.Problem, exception.Message));
            return new SetupReport(Provider, settings, []);
        }
        catch (HttpRequestException exception)
        {
            settings.Add(new SetupFinding("Endpoints", SetupStatus.Problem, $"Could not reach Stripe: {exception.Message}"));
            return new SetupReport(Provider, settings, []);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            settings.Add(new SetupFinding("Endpoints", SetupStatus.Problem, "Stripe did not answer in time. Try again shortly."));
            return new SetupReport(Provider, settings, []);
        }

        var matching = all.Where(endpoint => StripeEndpoints.PointsAt(endpoint, context.WebhookPath)).ToList();
        if (matching.Count == 0)
        {
            settings.Add(new SetupFinding(
                "Endpoints",
                SetupStatus.Problem,
                $"No webhook endpoint in this mode points at {context.WebhookPath}, so Stripe sends this app nothing. "
                + "Add one in the Dashboard, under Developers, Webhooks."
                + (all.Count > 0 ? " The ones there point at:" : string.Empty))
            {
                Items = all.Select(endpoint => endpoint.TextOf("url") ?? "(no URL)").ToList(),
            });
            return new SetupReport(Provider, settings, []);
        }

        settings.Add(new SetupFinding(
            "Endpoints",
            SetupStatus.Ok,
            matching.Count == 1
                ? $"One endpoint points at {context.WebhookPath}."
                : $"{matching.Count} endpoints point at {context.WebhookPath}, one per deployment if the account serves several."));

        var destinations = matching
            .Select(endpoint => Destination(endpoint, context))
            .OrderByDescending(destination => destination.AtThisHost)
            .ToList();

        return new SetupReport(Provider, settings, destinations);
    }

    // ── This app's settings ──────────────────────────────────────────────────────────────────────────

    private SetupFinding KeyFinding(bool keySet)
    {
        if (!keySet)
        {
            return new SetupFinding(
                "Secret key", SetupStatus.Problem,
                "SecretKey is not set, so nothing at Stripe can be checked, and checkout cannot start.");
        }

        var key = _options.SecretKey!;
        var kind = key.StartsWith("rk_", StringComparison.Ordinal) ? "a restricted key" : "a secret key";
        var mode = IsLive ? "live" : key.Contains("_test_", StringComparison.Ordinal) ? "test mode" : null;

        return mode is null
            ? new SetupFinding(
                "Secret key", SetupStatus.Warning,
                "SecretKey is set, but is neither a test nor a live key (sk_test_, sk_live_, rk_test_ or rk_live_): Stripe will refuse it.")
            : new SetupFinding("Secret key", SetupStatus.Ok, $"SecretKey is set: {kind} for {mode}.");
    }

    private SetupFinding SecretFinding()
    {
        if (string.IsNullOrWhiteSpace(_options.WebhookSecret))
        {
            return new SetupFinding(
                "Webhook secret", SetupStatus.Problem,
                "WebhookSecret is not set, so every delivery is rejected. It is the endpoint's signing secret, whsec_…, shown when the endpoint is made.");
        }

        // Stripe returns an endpoint's secret only from the call that makes it, so there is nothing to compare with.
        return _options.WebhookSecret.StartsWith("whsec_", StringComparison.Ordinal)
            ? new SetupFinding(
                "Webhook secret", SetupStatus.Info,
                "WebhookSecret is set, but can't be checked: Stripe shows an endpoint's signing secret only when the endpoint is made. "
                + "A wrong one shows as mismatch rejections in Deliveries.")
            : new SetupFinding(
                "Webhook secret", SetupStatus.Warning,
                "WebhookSecret is set, but doesn't start with whsec_, as an endpoint's signing secret does. Every delivery would be rejected as a mismatch.");
    }

    private SetupFinding SigningKeyFinding() => string.IsNullOrWhiteSpace(_options.CheckoutSigningKey)
        ? new SetupFinding(
            "Checkout signing key", SetupStatus.Problem,
            "CheckoutSigningKey is not set, so checkout cannot start, and no purchase raises Purchased. "
            + "Set a long random value of its own, the same on every instance of the app.")
        : new SetupFinding(
            "Checkout signing key", SetupStatus.Ok,
            "CheckoutSigningKey is set. Checkouts are signed with it, and purchases checked against it; never shown.");

    private bool IsLive => _options.SecretKey?.Contains("_live_", StringComparison.Ordinal) == true;

    // ── An endpoint ──────────────────────────────────────────────────────────────────────────────────

    private SetupDestination Destination(JsonElement endpoint, SetupCheckContext context)
    {
        var findings = new List<SetupFinding>
        {
            endpoint.TextOf("status") == "disabled"
                ? new SetupFinding("Enabled", SetupStatus.Problem, "Disabled: Stripe sends it nothing until it is enabled again.")
                : new SetupFinding("Enabled", SetupStatus.Ok, "Enabled."),
            ModeFinding(endpoint),
        };
        findings.AddRange(EventFindings(endpoint));
        findings.Add(VersionFinding(endpoint));
        findings.Add(new SetupFinding(
            "Secret", SetupStatus.Info,
            "Can't be compared with this app's WebhookSecret: Stripe shows an endpoint's signing secret only when the endpoint is made."));

        return new SetupDestination(
            endpoint.TextOf("id") ?? string.Empty,
            endpoint.TextOf("description") ?? "(no description)",
            endpoint.TextOf("url") ?? string.Empty,
            UsesThisSecret: false,
            AtThisHost: StripeEndpoints.AtHost(endpoint, context),
            findings);
    }

    // The list only ever holds the key's own mode's endpoints, but one in the other mode would sign with a secret this
    // app's deployment isn't meant to have.
    private SetupFinding ModeFinding(JsonElement endpoint)
    {
        var live = endpoint.IsTrue("livemode");
        return live == IsLive
            ? new SetupFinding("Mode", SetupStatus.Ok, live ? "Live, as the key is." : "Test mode, as the key is.")
            : new SetupFinding("Mode", SetupStatus.Problem, live ? "Live, but the key is for test mode." : "Test mode, but the key is live.");
    }

    private static IEnumerable<SetupFinding> EventFindings(JsonElement endpoint)
    {
        var subscribed = endpoint.ArrayOf("enabled_events")
            .Select(name => name.ValueKind == JsonValueKind.String ? name.GetString() : null)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        if (subscribed.Contains("*"))
        {
            yield return new SetupFinding(
                "Events", SetupStatus.Ok, $"Subscribed to every event, the {StripeEvents.MappedEvents.Count} PaySignal maps among them.");
            yield return new SetupFinding(
                "Other events", SetupStatus.Info,
                "Every other event is acknowledged and logged as ignored. Subscribing to only the ones PaySignal maps quietens the log.");
            yield break;
        }

        var missing = StripeEvents.MappedEvents.Where(name => !subscribed.Contains(name)).ToList();
        yield return missing.Count == 0
            ? new SetupFinding("Events", SetupStatus.Ok, $"Subscribed to all {StripeEvents.MappedEvents.Count} events PaySignal maps.")
            : new SetupFinding(
                "Events", SetupStatus.Problem,
                $"Not subscribed to {missing.Count} of the {StripeEvents.MappedEvents.Count} events PaySignal maps. Stripe never sends them, so what they report never reaches the app:")
            {
                Items = missing,
            };

        var extra = subscribed.Except(StripeEvents.MappedEvents).Order(StringComparer.Ordinal).ToList();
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

    // An endpoint's version is fixed when it is made. One made without a version sends the account's default, which
    // can't be read through the API, and changes when the account is upgraded.
    private static SetupFinding VersionFinding(JsonElement endpoint) => endpoint.TextOf("api_version") switch
    {
        StripeApiClient.ApiVersion => new SetupFinding(
            "API version", SetupStatus.Ok, $"Sends version {StripeApiClient.ApiVersion} payloads, the ones PaySignal reads."),
        null => new SetupFinding(
            "API version", SetupStatus.Warning,
            $"Sends the account's default version, which changes when the account is upgraded; PaySignal reads {StripeApiClient.ApiVersion}. "
            + "Make the endpoint again with that version."),
        var version => new SetupFinding(
            "API version", SetupStatus.Warning,
            $"Sends version {version} payloads; PaySignal reads {StripeApiClient.ApiVersion}. Make the endpoint again with that version."),
    };
}
