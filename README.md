# PaySignal for ASP.NET Core

The backend of [PaySignal](https://github.com/paysignal/paysignal), a library for payment integration. It adds
the webhook endpoint the payment provider calls, verifies each event, and calls your handlers with a
provider-neutral signal. It also makes the calls your app needs to the provider: start a checkout, open the
customer portal, read a transaction, cancel a subscription.

It runs in your app and stores nothing by default. The browser side is
[PaySignal Web Components](https://github.com/paysignal/paysignal-ui), whose elements post to routes you build
with this package.

## Installation

```bash
dotnet add package PaySignal
```

It targets .NET 10.0 and later. To keep the [admin area](#admin-area)'s delivery log in DynamoDB, add
`PaySignal.DynamoDb` the same way.

## Configuration

The settings go in `appsettings.json`, under `PaySignal`. For Paddle:

```json
{
  "PaySignal": {
    "Paddle": {
      "ApiUrl": "https://api.paddle.com",
      "ApiKey": "…",
      "WebhookSecret": "…",
      "CheckoutSigningKey": "…"
    }
  }
}
```

`ApiUrl` is `https://sandbox-api.paddle.com` for the sandbox.
`WebhookSecret` is the secret of the Paddle notification destination that
points at this app. For Stripe:

```json
{
  "PaySignal": {
    "Stripe": {
      "SecretKey": "sk_live_…",
      "WebhookSecret": "whsec_…",
      "CheckoutSigningKey": "…"
    }
  }
}
```

A `sk_test_` key is for test mode. `WebhookSecret` is the signing secret of
the Stripe webhook endpoint that points at this app, shown when the endpoint
is made.

For either provider, `CheckoutSigningKey` is a long random secret of your own,
such as `openssl rand -base64 32`, the same on every instance.

## Use

Register the provider, `AddPaddle()` or `AddStripe()`, and a handler for
each signal your app acts on:

```csharp
builder.Services
    .AddPaySignal(builder.Configuration)   // reads the PaySignal section
    .AddPaddle()                           // or .AddStripe()
    .AddHandler<Purchased, GrantAccess>()
    .AddHandler<Ended, RevokeAccess>();

app.MapPaySignal();   // POST /paysignal/webhook/{provider}
```

```csharp
public sealed class GrantAccess : IPaymentHandler<Purchased>
{
    public Task HandleAsync(Purchased signal, CancellationToken cancellationToken)
    {
        // signal.Subject and signal.Item are what your server sent with the checkout.
        return Task.CompletedTask;
    }
}
```

The signals are `Purchased`, `Renewed`, `RenewalChanged`, `Ended`, `Refunded`, `ChargedBack` and
`ChargebackReversed`. Only `Purchased` carries the subject and item; the rest identify the payment by `Refs`, and
your app looks it up in its own records. A handler that throws makes the webhook answer non-2xx, so the provider
redelivers and every handler for the event runs again: set state from the signal rather than incrementing it.

### The routes the web components post to

The actions go through `IPaySignal`, from routes of your own. Who may buy, and whose subscription it is, are your
checks, made before you call. Both routes take only JSON.

`<paysignal-buy>` posts the `item` the buyer chose. Your route maps it to a price in the provider and starts the
checkout. The item comes back in `Purchased.Item`, so it is your own identifier for what was bought.

```csharp
// record CheckoutBody(string Item);   what <paysignal-buy> posts
app.MapPost("/api/checkout", async (CheckoutBody body, ClaimsPrincipal user, IPaySignal paySignal, CancellationToken ct) =>
{
    var priceId = Catalogue.PriceFor(body.Item);   // your own item → the provider's price id, never from the request
    // UserId(user) is the subject: your opaque id for the buyer, never an email, since the provider keeps it.
    var session = await paySignal.CreateCheckoutAsync(new CheckoutRequest(priceId, UserId(user), body.Item), cancellationToken: ct);
    return Results.Ok(session);   // { transactionId, checkoutUrl }, which the element follows
}).RequireAuthorization();
```

With Stripe, the request also takes `ReturnUrl`: the page Stripe's hosted
checkout sends the buyer back to, with `_ptxn` set to the session's id.
`<paysignal-buy>` then has no `checkout-url`, and follows `checkoutUrl` to
Stripe's page.

`<paysignal-portal>` posts to the portal route, which answers where to send the buyer to manage their billing:

```csharp
app.MapPost("/api/billing/portal", async (HttpRequest request, ClaimsPrincipal user, IPaySignal paySignal, CancellationToken ct) =>
{
    // This route reads no body, so ASP.NET Core doesn't check its content type: check it yourself.
    if (!request.HasJsonContentType())
        return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

    var (customerId, subscriptionId) = await Billing.ForUserAsync(UserId(user), ct);   // kept from Purchased.Refs
    var portalUrl = await paySignal.CreatePortalSessionAsync(new PortalRequest(customerId, [subscriptionId]), cancellationToken: ct);
    return Results.Ok(new { portalUrl });
}).RequireAuthorization();
```

The page the buyer returns to after paying can arrive before the webhook. It reads the transaction with
`GetPurchaseAsync`, whose `IsCompleted` is true once the payment is taken.

## Admin area

An opt-in page for your staff at `/paysignal/admin`, served by the same
`MapPaySignal()`: every webhook delivery logged, this app's settings checked
live against the provider's account, a reconciliation of what the provider
sent against what arrived, counts per day, and a test event from Paddle's
simulator. The delivery log is the one thing PaySignal stores, in a DynamoDB
table you create.

```csharp
builder.Services
    .AddPaySignal(builder.Configuration)
    .AddPaddle()
    .AddAdmin(admin => admin
        .AllowAccess(context => ValueTask.FromResult(IsStaff(context.User)))   // required: who may open it
        .UseDynamoDb("myapp-paysignal-log"));                                 // using PaySignal.DynamoDb
```

`AllowAccess` is the only gate and runs on every call the page makes. Never "any signed-in user": the log spans
every customer.

## Docs

[paysignal.dev/docs](https://paysignal.dev/docs/)

---

Licensed under the MIT License. See [LICENSE](LICENSE) for full terms.
