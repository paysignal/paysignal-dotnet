using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PaySignal.Stripe;

/// <summary>
/// The Stripe provider: verifies Stripe's webhooks and turns them into signals, and makes the four calls an app needs
/// — checkout, customer portal, read a purchase, cancel.
/// </summary>
/// <remarks>
/// A Stripe event leaves out much of what a signal needs: a Checkout Session's prices, a charge's refund, and which
/// checkout or invoice a refunded or disputed payment came from. The provider reads them, so a purchase, a refund and
/// a dispute each cost one to three calls to Stripe. A read that fails gives a <see cref="WebhookOutcome.Failed"/>
/// outcome naming the event: the delivery fails, and Stripe sends it again, for up to three days.
/// </remarks>
public sealed class StripeProvider : IPaymentProvider
{
    private const string SessionsRead = "Checkout Sessions: Read";

    // Reading a session as a purchase expands its invoice, which a restricted key may need a permission of its own for.
    private const string SessionWithInvoiceRead = "Checkout Sessions: Read and Invoices: Read";

    private readonly StripeOptions _options;
    private readonly StripeApiClient _api;

    /// <summary>Creates the provider over the named <c>stripe</c> HTTP client and its settings.</summary>
    public StripeProvider(IHttpClientFactory httpClientFactory, IOptions<StripeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
        _api = new StripeApiClient(httpClientFactory, options);
    }

    /// <summary>The provider's name: the webhook route segment, and <see cref="PaymentSignal.Provider"/> on every signal it raises.</summary>
    public const string ProviderName = StripeEvents.ProviderName;

    /// <summary>The name of the named HTTP client the provider calls Stripe through.</summary>
    public static string HttpClientName => StripeApiClient.HttpClientName;

    /// <summary>The version of Stripe's API the provider asks for and reads, which its webhook endpoint must send.</summary>
    public static string ApiVersion => StripeApiClient.ApiVersion;

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public async Task<WebhookOutcome> ReadWebhookAsync(
        WebhookRequest request, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var tolerance = TimeSpan.FromSeconds(_options.WebhookToleranceSeconds);
        var check = StripeSignature.Check(
            request.Header("Stripe-Signature") ?? string.Empty,
            request.Body,
            _options.WebhookSecret ?? string.Empty,
            now,
            tolerance);

        if (check != StripeSignatureCheck.Valid)
            return Reject(check, tolerance);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(request.Body);
        }
        catch (JsonException)
        {
            // Signed by Stripe but not JSON: nothing in it can be acted on, and a redelivery would be the same bytes,
            // so acknowledge it rather than have Stripe retry it for days.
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
            // Not handled here: handed on with the event named, and the receiver throws it once it has logged the
            // failed delivery under that event.
            catch (Exception exception)
            {
                outcome = WebhookOutcome.Failed(exception);
            }

            // Named for an ignored event too: it is the one a person most needs to find by id.
            return outcome.WithEvent(root.TextOf("id"), root.TextOf("type"), StripeEvents.OccurredAt(root));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Reads the price first, so the session's mode follows from it: a recurring price is a subscription, any other a
    /// one-time payment. The buyer returns to <see cref="CheckoutRequest.ReturnUrl"/> with <c>_ptxn</c> set to the
    /// session's id, the parameter a return page reads for every provider.
    /// </remarks>
    /// <exception cref="PaySignalException">
    /// <see cref="StripeOptions.CheckoutSigningKey"/> is not set, so the purchase could never be verified; there is no
    /// <see cref="CheckoutRequest.ReturnUrl"/>, which Stripe's hosted page needs; or Stripe is not configured or refused
    /// a call.
    /// </exception>
    public async Task<CheckoutSession> CreateCheckoutAsync(
        CheckoutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PriceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Item);

        // Refused before Stripe is asked: an unsigned checkout could be paid, and its purchase would then raise nothing.
        if (string.IsNullOrWhiteSpace(_options.CheckoutSigningKey))
        {
            throw new PaySignalException(
                "Stripe is not configured: the CheckoutSigningKey setting is empty, so it cannot sign a checkout, "
                + "and the purchase could never be verified.");
        }

        if (request.ReturnUrl is null)
        {
            throw new PaySignalException(
                "Stripe's checkout needs a ReturnUrl: its hosted page sends the buyer there once they have paid.");
        }

        var form = new List<KeyValuePair<string, string>>();
        var metadata = MetadataOf(request, _options.CheckoutSigningKey);

        var price = await _api
            .GetAsync($"/v1/prices/{Uri.EscapeDataString(request.PriceId)}", $"read price {request.PriceId}", "Prices: Read", cancellationToken)
            .ConfigureAwait(false);
        var mode = price.ObjectOf("recurring") is null ? "payment" : "subscription";

        form.Add(new("mode", mode));
        form.Add(new("line_items[0][price]", request.PriceId));
        form.Add(new("line_items[0][quantity]", "1"));
        form.Add(new("client_reference_id", request.Subject));
        form.Add(new("success_url", SuccessUrlOf(request.ReturnUrl)));
        if (request.CancelUrl is { } cancelUrl)
            form.Add(new("cancel_url", cancelUrl.AbsoluteUri));

        // Checkout makes a customer for a one-time payment only when it must, and without one the buyer's portal can
        // never be opened.
        if (mode == "payment")
            form.Add(new("customer_creation", "always"));

        if (!string.IsNullOrWhiteSpace(request.DiscountId))
            form.Add(new("discounts[0][coupon]", request.DiscountId));

        foreach (var (key, value) in metadata)
            form.Add(new($"metadata[{key}]", value));

        var session = await _api
            .PostAsync("/v1/checkout/sessions", form, "create a Checkout Session", "Checkout Sessions: Write", cancellationToken)
            .ConfigureAwait(false);

        var sessionId = session.TextOf("id") ?? throw new PaySignalException("Stripe did not return a Checkout Session id.");
        return new CheckoutSession(sessionId, session.TextOf("url"));
    }

    /// <inheritdoc />
    /// <remarks>
    /// Stripe's portal opens on the customer as a whole, so the request's subscription ids are not used. It needs a
    /// portal configuration saved in the Dashboard, under Settings, Billing, Customer portal.
    /// </remarks>
    public async Task<Uri> CreatePortalSessionAsync(
        PortalRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CustomerId);

        var form = new List<KeyValuePair<string, string>> { new("customer", request.CustomerId) };
        if (request.ReturnUrl is { } returnUrl)
            form.Add(new("return_url", returnUrl.AbsoluteUri));

        var portal = await _api
            .PostAsync("/v1/billing_portal/sessions", form, "open a customer portal session", "Customer portal: Write", cancellationToken)
            .ConfigureAwait(false);

        var url = portal.TextOf("url");
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var portalUri))
            throw new PaySignalException("Stripe did not return a portal URL.");

        return portalUri;
    }

    /// <inheritdoc />
    /// <param name="transactionId">The Checkout Session's id, as <see cref="CreateCheckoutAsync"/> returned it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<PurchaseLookup> GetPurchaseAsync(
        string transactionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);

        var session = await _api
            .GetAsync(SessionPath(transactionId), $"read Checkout Session {transactionId}", SessionWithInvoiceRead, cancellationToken)
            .ConfigureAwait(false);

        StripeEvents.TryReadPurchase(session, _options.CheckoutSigningKey, eventId: null, occurredAt: null, out var purchase, out _);
        return new PurchaseLookup(StripeEvents.IsPaidFor(session), purchase);
    }

    /// <inheritdoc />
    public async Task CancelSubscriptionAsync(
        string subscriptionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionId);

        var path = $"/v1/subscriptions/{Uri.EscapeDataString(subscriptionId)}";

        // Read before cancelling: Stripe doesn't say what a second cancel does, and a redelivered webhook will ask for
        // exactly that. One that never started, incomplete_expired, has nothing left to cancel either.
        var subscription = await _api
            .GetAsync(path, $"read subscription {subscriptionId}", "Subscriptions: Read", cancellationToken)
            .ConfigureAwait(false);

        if (subscription.TextOf("status") is "canceled" or "incomplete_expired")
            return;

        // At once, with no final invoice and no proration: Stripe's defaults for a cancel.
        await _api
            .DeleteAsync(path, $"cancel subscription {subscriptionId}", "Subscriptions: Write", cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<WebhookOutcome> OutcomeOfAsync(JsonElement root, CancellationToken cancellationToken)
    {
        if (StripeEvents.ObjectOf(root) is not { } data)
            return WebhookOutcome.Ignored(StripeEvents.WhyIgnored(root));

        return root.TextOf("type") switch
        {
            "checkout.session.completed" or "checkout.session.async_payment_succeeded" =>
                await PurchaseOutcomeAsync(root, data, cancellationToken).ConfigureAwait(false),
            "charge.refunded" => await RefundOutcomeAsync(root, data, cancellationToken).ConfigureAwait(false),
            "charge.dispute.funds_withdrawn" or "charge.dispute.funds_reinstated" =>
                await DisputeOutcomeAsync(root, data, cancellationToken).ConfigureAwait(false),
            _ => StripeEvents.Read(root) is { } signal
                ? WebhookOutcome.Accepted(signal)
                : WebhookOutcome.Ignored(StripeEvents.WhyIgnored(root)),
        };
    }

    // A completed session is checked on what the event carries first, so a session that can't be a purchase, such as
    // one from a Payment Link, costs no call. One that may be is read again with its line items and invoice.
    private async Task<WebhookOutcome> PurchaseOutcomeAsync(JsonElement root, JsonElement session, CancellationToken cancellationToken)
    {
        var label = StripeEvents.LabelOf(root);
        if (StripeEvents.WhyNotPurchase(session, _options.CheckoutSigningKey) is { } whyNot)
            return WebhookOutcome.Ignored($"{label}: {whyNot}");

        var sessionId = session.TextOf("id")!;
        var read = await _api
            .FindAsync(SessionPath(sessionId), $"read Checkout Session {sessionId}, for the prices it bought", SessionWithInvoiceRead, cancellationToken)
            .ConfigureAwait(false);

        // Sent again, it would find nothing again, so it is acknowledged rather than failed.
        if (read is not { } found)
            return WebhookOutcome.Ignored($"{label}: Stripe has no Checkout Session {sessionId} for this key to read. Sending it again would change nothing.");

        return StripeEvents.TryReadPurchase(found, _options.CheckoutSigningKey, root.TextOf("id"), StripeEvents.OccurredAt(root), out var purchase, out var why)
            ? WebhookOutcome.Accepted(purchase)
            : WebhookOutcome.Ignored($"{label}: {why}");
    }

    // charge.refunded comes for every refund on a charge; the charge's refunded is true once they add up to all of it.
    private async Task<WebhookOutcome> RefundOutcomeAsync(JsonElement root, JsonElement charge, CancellationToken cancellationToken)
    {
        var label = StripeEvents.LabelOf(root);
        var chargeId = charge.TextOf("id");
        if (chargeId is null || charge.IdOf("payment_intent") is not { } paymentIntentId)
            return WebhookOutcome.Ignored($"{label}: it names no charge or no payment intent.");

        if (!charge.IsTrue("refunded"))
        {
            return WebhookOutcome.Ignored(
                $"{label}: charge {chargeId} is refunded in part. Refunded is raised once the refunds on it add up to all of it.");
        }

        // A charge's refunds aren't in its payload. The newest is the one that made it whole.
        var refunds = await _api
            .GetAsync($"/v1/refunds?charge={Uri.EscapeDataString(chargeId)}&limit=1", $"list the refunds of charge {chargeId}", "Refunds: Read", cancellationToken)
            .ConfigureAwait(false);
        var refundId = refunds.ArrayOf("data").Select(refund => refund.TextOf("id")).FirstOrDefault();

        if (await PaymentOfAsync(paymentIntentId, cancellationToken).ConfigureAwait(false) is not { } payment)
            return WebhookOutcome.Ignored($"{label}: {WhyNotOurs(paymentIntentId)}");

        return WebhookOutcome.Accepted(new Refunded(
            StripeEvents.ProviderName,
            payment.RefsWith(refundId, charge.IdOf("customer")),
            root.TextOf("id"),
            StripeEvents.OccurredAt(root)));
    }

    // A dispute is a chargeback once the money leaves (funds_withdrawn), and reversed once it comes back
    // (funds_reinstated), whatever the dispute's status says at the time.
    private async Task<WebhookOutcome> DisputeOutcomeAsync(JsonElement root, JsonElement dispute, CancellationToken cancellationToken)
    {
        var label = StripeEvents.LabelOf(root);
        if (dispute.TextOf("id") is not { } disputeId || dispute.IdOf("payment_intent") is not { } paymentIntentId)
            return WebhookOutcome.Ignored($"{label}: it names no dispute or no payment intent.");

        if (await PaymentOfAsync(paymentIntentId, cancellationToken).ConfigureAwait(false) is not { } payment)
            return WebhookOutcome.Ignored($"{label}: {WhyNotOurs(paymentIntentId)}");

        var refs = payment.RefsWith(disputeId, customerId: null);
        var eventId = root.TextOf("id");
        var occurredAt = StripeEvents.OccurredAt(root);

        return WebhookOutcome.Accepted(root.TextOf("type") == "charge.dispute.funds_withdrawn"
            ? new ChargedBack(StripeEvents.ProviderName, refs, eventId, occurredAt)
            : new ChargebackReversed(StripeEvents.ProviderName, refs, eventId, occurredAt));
    }

    /// <summary>
    /// Which purchase or renewal a payment was, as the signals name it: the Checkout Session for a payment a checkout
    /// took, a subscription's first included, and the invoice for any later one. Null for a payment that came from
    /// neither, which no PaySignal signal has named.
    /// </summary>
    /// <remarks>
    /// Since 2025-03-31 a charge names no invoice, so the invoice is found from the payment intent through the invoice
    /// payments. A subscription's first invoice is paid by the checkout that made the subscription, which names the
    /// payment intent of neither: it is found by the subscription.
    /// </remarks>
    private async Task<StripePayment?> PaymentOfAsync(string paymentIntentId, CancellationToken cancellationToken)
    {
        var escaped = Uri.EscapeDataString(paymentIntentId);

        // A one-time payment: its session names the payment intent.
        var sessions = await _api
            .GetAsync($"/v1/checkout/sessions?payment_intent={escaped}", $"find the Checkout Session of payment {paymentIntentId}", SessionsRead, cancellationToken)
            .ConfigureAwait(false);
        if (sessions.ArrayOf("data").FirstOrDefault() is { ValueKind: JsonValueKind.Object } session && session.TextOf("id") is { } sessionId)
            return new StripePayment(sessionId, session.IdOf("subscription"), session.IdOf("customer"));

        var payments = await _api
            .GetAsync(
                $"/v1/invoice_payments?payment[type]=payment_intent&payment[payment_intent]={escaped}&expand[]=data.invoice",
                $"find the invoice of payment {paymentIntentId}",
                "Invoices: Read",
                cancellationToken)
            .ConfigureAwait(false);
        var invoice = payments.ArrayOf("data").Select(payment => payment.ObjectOf("invoice")).FirstOrDefault(found => found is not null);
        if (invoice is not { } paid || paid.TextOf("id") is not { } invoiceId)
            return null;

        var subscriptionId = StripeEvents.SubscriptionOf(paid);
        var customerId = paid.IdOf("customer");

        // A subscription's first payment: the purchase signal named its checkout, so its refund or dispute does too.
        if (paid.TextOf("billing_reason") == "subscription_create" && subscriptionId is not null)
        {
            var bySubscription = await _api
                .GetAsync(
                    $"/v1/checkout/sessions?subscription={Uri.EscapeDataString(subscriptionId)}",
                    $"find the Checkout Session of subscription {subscriptionId}",
                    SessionsRead,
                    cancellationToken)
                .ConfigureAwait(false);

            if (bySubscription.ArrayOf("data").FirstOrDefault(candidate => candidate.IdOf("invoice") == invoiceId).TextOf("id") is { } checkoutId)
                return new StripePayment(checkoutId, subscriptionId, customerId);
        }

        return new StripePayment(invoiceId, subscriptionId, customerId);
    }

    private static string WhyNotOurs(string paymentIntentId) =>
        $"payment {paymentIntentId} came from no Checkout Session and no invoice, so no signal has named it. "
        + "It was taken elsewhere on the account, such as in the Dashboard.";

    // The session as a purchase is read: with the prices it bought and the invoice it paid, which a webhook leaves out.
    private static string SessionPath(string sessionId) =>
        $"/v1/checkout/sessions/{Uri.EscapeDataString(sessionId)}?expand[]=line_items&expand[]=invoice";

    /// <summary>
    /// The return URL with <c>_ptxn={CHECKOUT_SESSION_ID}</c> added, braces as they are: Stripe puts the session's id
    /// in their place only when it finds them written so, and a <see cref="Uri"/> would escape them.
    /// </summary>
    internal static string SuccessUrlOf(Uri returnUrl)
    {
        var url = returnUrl.AbsoluteUri;
        var fragment = url.IndexOf('#', StringComparison.Ordinal);
        var (beforeFragment, fragmentPart) = fragment < 0 ? (url, string.Empty) : (url[..fragment], url[fragment..]);
        var separator = beforeFragment.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{beforeFragment}{separator}_ptxn={{CHECKOUT_SESSION_ID}}{fragmentPart}";
    }

    private static List<KeyValuePair<string, string>> MetadataOf(CheckoutRequest request, string signingKey)
    {
        var appData = request.AppData ?? new Dictionary<string, string>();
        var metadata = new List<KeyValuePair<string, string>>
        {
            new(StripeEvents.SubjectKey, request.Subject),
            new(StripeEvents.ItemKey, request.Item),
        };

        foreach (var (key, value) in appData)
        {
            if (StripeEvents.ReservedKeys.Contains(key, StringComparer.Ordinal))
            {
                throw new ArgumentException(
                    $"The app data key '{key}' is reserved: PaySignal stamps it itself.",
                    nameof(request));
            }

            // metadata[a[b]] is a nested object to Stripe, which refuses it, and a buyer would never get to pay.
            if (key.Contains('[') || key.Contains(']'))
            {
                throw new ArgumentException(
                    $"The app data key '{key}' holds a bracket, which Stripe reads as nesting: metadata keys can't contain [ or ].",
                    nameof(request));
            }

            metadata.Add(new(key, value));
        }

        metadata.Add(new(
            StripeEvents.SignatureKey,
            CheckoutSignature.Sign(signingKey, request.PriceId, request.Subject, request.Item, appData)));
        return metadata;
    }

    private static WebhookOutcome Reject(StripeSignatureCheck check, TimeSpan tolerance) => check switch
    {
        StripeSignatureCheck.SecretNotConfigured => WebhookOutcome.Rejected(
            WebhookRejection.SecretNotConfigured, "the Stripe webhook secret is not configured"),
        StripeSignatureCheck.NoSignature => WebhookOutcome.Rejected(
            WebhookRejection.NoSignature, "request carried no Stripe-Signature header"),
        StripeSignatureCheck.Malformed => WebhookOutcome.Rejected(
            WebhookRejection.Malformed, "Stripe-Signature header was malformed"),
        StripeSignatureCheck.Stale => WebhookOutcome.Rejected(
            WebhookRejection.Stale,
            $"signature timestamp was outside the {tolerance.TotalSeconds:F0}s tolerance (clock skew, a replay, or a slow cold start)"),
        _ => WebhookOutcome.Rejected(
            WebhookRejection.Mismatch, "signature did not match the configured secret"),
    };

    /// <summary>Which purchase or renewal a payment was: the ids a refund's or a dispute's signal carries.</summary>
    private sealed record StripePayment(string TransactionId, string? SubscriptionId, string? CustomerId)
    {
        public PaymentRefs RefsWith(string? adjustmentId, string? customerId) =>
            new(TransactionId, SubscriptionId, CustomerId ?? customerId, adjustmentId);
    }
}
