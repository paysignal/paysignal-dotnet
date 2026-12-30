using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace PaySignal.Paddle;

/// <summary>
/// The Paddle provider: verifies Paddle's webhooks and turns them into signals, and makes the
/// four calls an app needs — checkout, customer portal, read a transaction, cancel.
/// </summary>
public sealed class PaddleProvider : IPaymentProvider
{
    private readonly PaddleOptions _options;
    private readonly PaddleApiClient _api;

    /// <summary>Creates the provider over the named <c>paddle</c> HTTP client and its settings.</summary>
    public PaddleProvider(IHttpClientFactory httpClientFactory, IOptions<PaddleOptions> options)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
        _api = new PaddleApiClient(httpClientFactory, options);
    }

    /// <summary>The provider's name: the webhook route segment, and <see cref="PaymentSignal.Provider"/> on every signal it raises.</summary>
    public const string ProviderName = PaddleEvents.ProviderName;

    /// <summary>The name of the named HTTP client the provider calls Paddle through.</summary>
    public static string HttpClientName => PaddleApiClient.HttpClientName;

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    /// <remarks>
    /// An approved refund Paddle doesn't mark <c>full</c> reads its transaction with its adjustments
    /// (<c>transaction.read</c> and <c>adjustment.read</c>), to see whether the refunds on it add up to
    /// what was paid. A read Paddle refuses, doesn't answer, or answers with no grand total gives a
    /// <see cref="WebhookOutcome.Failed"/> outcome naming the event: the delivery fails, and Paddle sends
    /// it again.
    /// </remarks>
    public async Task<WebhookOutcome> ReadWebhookAsync(
        WebhookRequest request, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var tolerance = TimeSpan.FromSeconds(_options.WebhookToleranceSeconds);
        var check = PaddleSignature.Check(
            request.Header("Paddle-Signature") ?? string.Empty,
            request.Body,
            _options.WebhookSecret ?? string.Empty,
            now,
            tolerance);

        if (check != SignatureCheck.Valid)
            return Reject(check, tolerance);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(request.Body);
        }
        catch (JsonException)
        {
            // Signed by Paddle but not JSON: nothing in it can be acted on, and a redelivery would
            // be the same bytes, so acknowledge it rather than have Paddle retry it for days.
            return WebhookOutcome.Ignored("the body is signed but is not JSON, so nothing in it can be acted on.");
        }

        using (document)
        {
            var root = document.RootElement;

            WebhookOutcome outcome;
            try
            {
                outcome = await OutcomeOfAsync(root, cancellationToken).ConfigureAwait(false);
            }
            // Not handled here: handed on with the event named, and the receiver throws it once it has logged
            // the failed delivery under that event.
            catch (Exception exception)
            {
                outcome = WebhookOutcome.Failed(exception);
            }

            // Named for an ignored event too: it is the one a person most needs to find by id.
            return outcome.WithEvent(root.TextOf("event_id"), root.TextOf("event_type"), root.TimeOf("occurred_at"));
        }
    }

    /// <inheritdoc />
    /// <exception cref="PaySignalException">
    /// <see cref="PaddleOptions.CheckoutSigningKey"/> is not set, so the purchase could never be verified;
    /// or Paddle is not configured or refused the call.
    /// </exception>
    public async Task<CheckoutSession> CreateCheckoutAsync(
        CheckoutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PriceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Item);

        // Refused before Paddle is asked: an unsigned checkout could be paid, and its purchase would then
        // raise nothing.
        if (string.IsNullOrWhiteSpace(_options.CheckoutSigningKey))
        {
            throw new PaySignalException(
                "Paddle is not configured: the CheckoutSigningKey setting is empty, so it cannot sign a checkout, "
                + "and the purchase could never be verified.");
        }

        var body = new JsonObject
        {
            ["items"] = new JsonArray(new JsonObject { ["price_id"] = request.PriceId, ["quantity"] = 1 }),
            ["custom_data"] = CustomDataOf(request, _options.CheckoutSigningKey),
        };

        // No ReturnUrl: Paddle accepts checkout.settings.success_url on a transaction and drops it. The
        // checkout page sends the buyer back itself, to the return-url it was deployed with.
        if (!string.IsNullOrWhiteSpace(_options.CheckoutUrl))
            body["checkout"] = new JsonObject { ["url"] = _options.CheckoutUrl };

        if (!string.IsNullOrWhiteSpace(request.DiscountId))
            body["discount_id"] = request.DiscountId;

        var data = await _api
            .SendAsync(HttpMethod.Post, "/transactions", body, "create a transaction", "transaction.write", cancellationToken)
            .ConfigureAwait(false);

        var transactionId = data.TextOf("id")
            ?? throw new PaySignalException("Paddle did not return a transaction ID.");

        // Paddle builds the hosted checkout URL itself, from the default payment link on the seller
        // account or from the checkout.url sent above, and returns it on the transaction. It is null
        // when neither is set, which the app reports rather than redirecting nowhere.
        return new CheckoutSession(transactionId, data.ObjectOf("checkout")?.TextOf("url"));
    }

    /// <inheritdoc />
    /// <remarks>
    /// Paddle answers with a link to the portal's overview, and a set of links for each subscription asked for.
    /// For a request that names one subscription, the URL is that subscription's page (its
    /// <c>view_subscription</c> link). For none or several, or when Paddle sends no page for it, the URL is the
    /// overview.
    /// </remarks>
    public async Task<Uri> CreatePortalSessionAsync(
        PortalRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CustomerId);

        var body = new JsonObject();
        if (request.SubscriptionIds is { Count: > 0 } subscriptionIds)
            body["subscription_ids"] = new JsonArray(subscriptionIds.Select(id => (JsonNode?)id).ToArray());

        var data = await _api
            .SendAsync(
                HttpMethod.Post,
                $"/customers/{Uri.EscapeDataString(request.CustomerId)}/portal-sessions",
                body,
                "open a customer portal session",
                "customer_portal_session.write",
                cancellationToken)
            .ConfigureAwait(false);

        var urls = data.ObjectOf("urls");

        // One subscription: its own page, so a buyer with several lands on the one the app showed them,
        // not on a list of all of them.
        if (urls is { } links
            && request.SubscriptionIds is [var subscriptionId]
            && SubscriptionPageOf(links, subscriptionId) is { } subscriptionPage)
            return subscriptionPage;

        var portalUrl = urls?.ObjectOf("general")?.TextOf("overview");
        if (portalUrl is null || !Uri.TryCreate(portalUrl, UriKind.Absolute, out var portalUri))
            throw new PaySignalException("Paddle did not return a portal URL.");

        return portalUri;
    }

    /// <inheritdoc />
    public async Task<PurchaseLookup> GetPurchaseAsync(
        string transactionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);

        var data = await _api
            .SendAsync(
                HttpMethod.Get,
                $"/transactions/{Uri.EscapeDataString(transactionId)}",
                body: null,
                "read the transaction",
                "transaction.read",
                cancellationToken)
            .ConfigureAwait(false);

        PaddleEvents.TryReadPurchase(data, _options.CheckoutSigningKey, eventId: null, occurredAt: null, out var purchase, out _);
        return new PurchaseLookup(PaddleEvents.IsPaidFor(data), purchase);
    }

    /// <inheritdoc />
    public async Task CancelSubscriptionAsync(
        string subscriptionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);

        var path = $"/subscriptions/{Uri.EscapeDataString(subscriptionId)}";

        // Read before cancelling: Paddle rejects a cancel on a subscription it has already
        // cancelled, and a redelivered webhook will ask for exactly that.
        var subscription = await _api
            .SendAsync(HttpMethod.Get, path, body: null, $"read subscription {subscriptionId}", "subscription.read", cancellationToken)
            .ConfigureAwait(false);

        if (subscription.TextOf("status") == "canceled")
            return;

        await _api
            .SendAsync(
                HttpMethod.Post,
                $"{path}/cancel",
                new JsonObject { ["effective_from"] = "immediately" },
                $"cancel subscription {subscriptionId}",
                "subscription.write",
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<WebhookOutcome> OutcomeOfAsync(JsonElement root, CancellationToken cancellationToken)
    {
        if (PaddleEvents.Read(root, _options.CheckoutSigningKey) is { } signal)
            return WebhookOutcome.Accepted(signal);

        if (PaddleEvents.PartialRefundOf(root) is { } refund)
            return await OutcomeOfPartialRefundAsync(root, refund, cancellationToken).ConfigureAwait(false);

        return WebhookOutcome.Ignored(PaddleEvents.WhyIgnored(root, _options.CheckoutSigningKey));
    }

    // The dashboard marks a refund partial even when it gives back the whole payment, and a payment can be given
    // back in several refunds, so the transaction's total and its other refunds decide.
    private async Task<WebhookOutcome> OutcomeOfPartialRefundAsync(
        JsonElement root, PartialRefund refund, CancellationToken cancellationToken)
    {
        var operation = $"read transaction {refund.TransactionId}, to see whether refund {refund.AdjustmentId} gives back all of it";
        var transaction = await _api
            .FindAsync(
                $"/transactions/{Uri.EscapeDataString(refund.TransactionId)}?include=adjustments",
                operation,
                // An included entity needs its own read permission.
                "transaction.read and adjustment.read",
                cancellationToken)
            .ConfigureAwait(false);

        // Sent again, it would find nothing again, so it is acknowledged rather than failed.
        if (transaction is not { } found)
            return WebhookOutcome.Ignored(PaddleEvents.WhyTransactionNotFound(root, refund));

        return PaddleEvents.RefundsAddUp(found, refund) switch
        {
            true => WebhookOutcome.Accepted(refund.Signal),
            false => WebhookOutcome.Ignored(PaddleEvents.WhyPartOfPayment(root, refund)),
            null => throw new PaySignalException($"Paddle's reply to {operation} names no grand total."),
        };
    }

    private static JsonObject CustomDataOf(CheckoutRequest request, string signingKey)
    {
        var appData = request.AppData ?? new Dictionary<string, string>();
        var customData = new JsonObject
        {
            [PaddleEvents.SubjectKey] = request.Subject,
            [PaddleEvents.ItemKey] = request.Item,
        };

        foreach (var (key, value) in appData)
        {
            if (PaddleEvents.ReservedKeys.Contains(key, StringComparer.Ordinal))
            {
                throw new ArgumentException(
                    $"The app data key '{key}' is reserved: PaySignal stamps it itself.",
                    nameof(request));
            }

            customData[key] = value;
        }

        customData[PaddleEvents.SignatureKey] =
            CheckoutSignature.Sign(signingKey, request.PriceId, request.Subject, request.Item, appData);
        return customData;
    }

    // The portal page of one subscription, from a portal session's urls, or null when Paddle sent no usable link
    // for it: the buyer then gets the overview rather than an error.
    private static Uri? SubscriptionPageOf(JsonElement urls, string subscriptionId)
    {
        var page = urls.ArrayOf("subscriptions")
            .Where(links => links.TextOf("id") == subscriptionId)
            .Select(links => links.TextOf("view_subscription"))
            .FirstOrDefault();

        return Uri.TryCreate(page, UriKind.Absolute, out var pageUri) ? pageUri : null;
    }

    private static WebhookOutcome Reject(SignatureCheck check, TimeSpan tolerance) => check switch
    {
        SignatureCheck.SecretNotConfigured => WebhookOutcome.Rejected(
            WebhookRejection.SecretNotConfigured, "the Paddle webhook secret is not configured"),
        SignatureCheck.NoSignature => WebhookOutcome.Rejected(
            WebhookRejection.NoSignature, "request carried no Paddle-Signature header"),
        SignatureCheck.Malformed => WebhookOutcome.Rejected(
            WebhookRejection.Malformed, "Paddle-Signature header was malformed"),
        SignatureCheck.Stale => WebhookOutcome.Rejected(
            WebhookRejection.Stale,
            $"signature timestamp was outside the {tolerance.TotalSeconds:F0}s tolerance (clock skew, a replay, or a slow cold start)"),
        _ => WebhookOutcome.Rejected(
            WebhookRejection.Mismatch, "signature did not match the configured secret"),
    };
}
