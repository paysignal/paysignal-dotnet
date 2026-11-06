# PaySignal for .NET

A payment layer for ASP.NET Core apps. When a payment happens, your app is told: PaySignal verifies the
provider's webhook, turns it into a neutral signal, and calls your handlers. It also makes the four calls an
app needs to the provider: start a checkout, open the customer portal, read a transaction, cancel a
subscription.

**It stores nothing by default.** No subscription state, no dedupe. The app records what it wants; the
library logs ids and codes only. The one opt-in exception is the delivery log behind the
[admin area](#admin-area), which an app turns on by naming a store for it.

Paddle is supported. Stripe is planned. The browser side is [`@paysignal/ui`](https://github.com/paysignal/paysignal-ui).

## Packages

Two packages, for net8.0 and later. `PaySignal` is everything but the delivery log's DynamoDB store:

| Namespace | What it is |
|---|---|
| `PaySignal` | The signals, the handler and provider interfaces, the dispatcher, `IPaySignal`, `IWebhookDelivery` |
| `PaySignal.AspNetCore` | `MapPaySignal`, the webhook route, `WebhookRequestReader` for apps that mount the receiver themselves, and `AddAdmin` |
| `PaySignal.Log` | The delivery log's entry and the two interfaces a store implements |
| `PaySignal.Setup` | What a provider's setup check reports, and the interface it implements |
| `PaySignal.Reconciliation` | What a provider's reconciliation check reports, and the interface it implements |
| `PaySignal.TestEvents` | The interface a provider implements to send a test event |
| `PaySignal.Paddle` | `PaddleProvider`, the only code that names Paddle |

`PaySignal.DynamoDb` adds `UseDynamoDb`, which keeps the delivery log in a DynamoDB table. It is a package
of its own so an app that keeps no log takes no AWS dependency.

A provider lives in a folder of its own and nothing outside it may name it; `ProviderIsolationTests`
enforces that. So when a second provider arrives, either can be split into a package of its own without
untangling anything, and app code keeps compiling because the namespaces do not change.

## Use

Register the provider and one handler per signal you care about:

```csharp
builder.Services
    .AddPaySignal(builder.Configuration)
    .AddPaddle()
    .AddHandler<Purchased, GrantAccess>()
    .AddHandler<Ended, RevokeAccess>();

app.MapPaySignal();   // POST /paysignal/webhook/{provider}
```

```csharp
public sealed class GrantAccess : IPaymentHandler<Purchased>
{
    public Task HandleAsync(Purchased signal, CancellationToken cancellationToken)
    {
        // signal.Subject, signal.Plan and signal.AppData are the values you sent with the checkout.
        // signal.PriceIds are the prices it paid for; signal.Refs the provider's transaction,
        // subscription and customer ids.
        return Task.CompletedTask;
    }
}
```

The signals are `Purchased`, `Renewed`, `RenewalChanged`, `Ended`, `Refunded`, `ChargedBack` and
`ChargebackReversed`. Only `Purchased` carries the subject and plan; the rest identify the payment by
`Refs`, and the app looks the rest up in its own records.

**`Purchased` is raised only for a checkout the app's server signed.** A buyer can open a Paddle checkout
in the browser with the checkout page's client token, for any price and with any custom data. So
`CreateCheckoutAsync` stamps a `signature` into the transaction's `custom_data`: an HMAC, keyed with
`CheckoutSigningKey`, over the price, the subject, the plan and every app data key and value. A completed
transaction raises `Purchased` only when its origin is a checkout's (`web` or `api`) and the signature verifies
for a price it bought. The subject, plan and app data are then the ones the app sent, and `PriceIds` says what
was paid for. Anything else raises nothing, and the log says why: a checkout opened in the browser, one changed
after it was signed, one made before checkouts were signed, and the transactions Paddle makes for an existing
subscription (a card change, a proration, a one-off charge), which carry that subscription's `custom_data`.
`GetPurchaseAsync` takes the same check.

**A handler that throws makes the webhook answer non-2xx, so the provider redelivers the event and every
handler for it runs again.** Set state from the signal rather than incrementing it, and queue slow work. A
handler's own timeout, such as an `HttpClient` call that runs out of time, is a failure like any other, and the
handlers after it still run. Only the request being cancelled, as when the provider hangs up, stops them.

**`RenewalChanged` says whether a subscription will renew, as it stands now.** `WillRenew` is true only while
the subscription is `active` or `trialing` with no cancel or pause scheduled. It is false once renewal is
switched off, while the subscription is paused or past due, and once it is cancelled: Paddle sends a
`subscription.updated` with status `canceled` at the same instant as the `subscription.canceled` that raises
`Ended`, in either order. Paused and past due raise no signal of their own, and the subscription hasn't ended:
access ends with `Ended`. Paddle can deliver a subscription's updates out of order, and redeliver an old one, so
keep the `OccurredAt` of the last `RenewalChanged` applied for the subscription, and skip one that is older.

**A signal serialises to the spec's JSON.** Serialised as a `PaymentSignal`, a signal is the `Signal` of
`spec/openapi.yaml` in `paysignal/paysignal`: a `signal` property naming its kind, written first, then its fields
under the spec's names (`provider`, `refs`, `eventId`, `occurredAt`, and `subject`, `plan`, `appData`,
`priceIds`, `termEndsAt`, `periodEndsAt` or `willRenew` for the signals that have them), whatever naming policy
your JSON options set. `appData`'s keys are written as you sent them, whatever dictionary key policy your options
set, with the reflection serialiser or a source-generated `JsonSerializerContext`. So a dispatcher of your own that queues signals can write them with
`JsonSerializer.Serialize<PaymentSignal>(signal)` and read each back as the right record with
`JsonSerializer.Deserialize<PaymentSignal>(json)`, and a worker in another language reads the same JSON. Reading
one back needs `signal` first, where it is written, unless your options set `AllowOutOfOrderMetadataProperties`
(.NET 9 and later): JSON from another writer may put it elsewhere. Serialised as its own type, `Purchased` say, a
signal has no `signal` property, so it can't be read back as a `PaymentSignal`.

The provider calls go through `IPaySignal`. They are services, not routes: who may buy, and whether a
transaction belongs to the caller, are the app's checks, made before it calls.

```csharp
// The subject is your own opaque id for the buyer, never an email address: the provider keeps it.
var session = await paySignal.CreateCheckoutAsync(
    new CheckoutRequest(priceId, userId, "pro"), cancellationToken: ct);
```

`CheckoutSession` serialises to `{ "transactionId": …, "checkoutUrl": … }`, the shape `<paysignal-checkout>`
reads, whatever naming policy your JSON options set, so the app's checkout route can answer with it as it is:

```csharp
// CheckoutBody is your own record for what the element posts: record CheckoutBody(string Plan).
app.MapPost("/api/checkout", async (CheckoutBody body, ClaimsPrincipal user, IPaySignal paySignal, CancellationToken ct) =>
{
    // The price comes from your own catalogue, never from the request: the browser controls the body.
    var priceId = Catalogue.PriceFor(body.Plan);
    var session = await paySignal.CreateCheckoutAsync(new CheckoutRequest(priceId, UserId(user), body.Plan), cancellationToken: ct);
    return Results.Ok(session);
}).RequireAuthorization();
```

The route takes only JSON. A minimal API route with a body parameter, as above, answers 415 to anything else,
which keeps a form posted from another site with the buyer's cookies from starting a checkout: the component
always sends `application/json`, and a form can't.

`CheckoutRequest.ReturnUrl` isn't sent to Paddle, which drops it: the checkout page sends the buyer back to the
`return-url` it was deployed with. The page the buyer lands on can arrive before the webhook, so it reads the
transaction with `GetPurchaseAsync`. `IsCompleted` is true once Paddle has taken payment and, for a recurring
price, made the subscription: the lookup's `Purchase` then names the subscription and the term end, as the
webhook's `Purchased` will. That is while the transaction is still `paid`. Paddle moves it on to `completed`,
and sends `transaction.completed`, about a second after it is paid, and the buyer can be on that page within
that second.

```csharp
// The customer id is the one the app kept from Purchased's Refs; the subscription is the one on screen.
var portalUrl = await paySignal.CreatePortalSessionAsync(
    new PortalRequest(customerId, [subscriptionId]), cancellationToken: ct);
```

`CreatePortalSessionAsync` returns where to send the buyer to manage their billing. For a request that names one
subscription, it is that subscription's page in Paddle's customer portal, so a buyer with several lands on the one
the app showed them, with its cancel and payment method links there. For none or several, or when Paddle's reply
has no page for the subscription, it is the portal's overview of everything the buyer has. The URL is signed in for the buyer and short-lived, so
send them to it at once rather than keeping it. `<paysignal-manage>` reads it as `{ "portalUrl": … }`.

The portal's route reads no body, so ASP.NET Core doesn't check its content type: check it yourself, so it takes
only JSON as the checkout route does.

```csharp
app.MapPost("/api/billing/portal", async (HttpRequest request, ClaimsPrincipal user, IPaySignal paySignal, CancellationToken ct) =>
{
    if (!request.HasJsonContentType())
        return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

    var (customerId, subscriptionId) = await Billing.ForUserAsync(UserId(user), ct);
    var portalUrl = await paySignal.CreatePortalSessionAsync(new PortalRequest(customerId, [subscriptionId]), cancellationToken: ct);
    return Results.Ok(new { portalUrl });
}).RequireAuthorization();
```

## Configuration

```json
{
  "PaySignal": {
    "Provider": "paddle",
    "Paddle": {
      "ApiUrl": "https://api.paddle.com",
      "ApiKey": "…",
      "WebhookSecret": "…",
      "CheckoutSigningKey": "…"
    }
  }
}
```

`Provider` is needed only once more than one is registered. `ApiUrl` is `https://sandbox-api.paddle.com`
for the sandbox. `AddPaddle(section)` reads the settings from another section for an app that already keeps
them elsewhere.

Two settings are left out above, since their defaults suit most apps:

| Setting | Default | |
|---|---|---|
| `PaySignal:MaxWebhookBodyBytes` | `262144` (256 KB) | The largest webhook body the route reads. A larger one is answered 413 and never verified: reading stops as soon as it passes the limit, or never starts when its `Content-Length` is already over it. The route is anonymous, and a provider's event is a few KB. |
| `PaySignal:Paddle:WebhookToleranceSeconds` | `5` | How far a webhook's signed timestamp may sit from now, either way. It is what stops a captured delivery being replayed. |

The app refuses to start, with an `OptionsValidationException` naming the setting, when `MaxWebhookBodyBytes` or
`WebhookToleranceSeconds` is not above 0, or `ApiUrl` is neither blank (the live API) nor an absolute http or
https address. Each would otherwise fail only once used: nearly every webhook rejected as stale, or the first call to
Paddle throwing.

Calls to Paddle ask for version 1 of its API (`Paddle-Version: 1`), the version of the webhook payloads too,
so the account's default version can't change what PaySignal reads. A call gives up after 10 seconds, since the
app's checkout endpoint, and the buyer at the button, wait on it.

`CheckoutSigningKey` is a secret of the app's own, kept on the server and the same on every instance: a long
random value, such as the output of `openssl rand -base64 32`. Without it `CreateCheckoutAsync` refuses to run,
and no purchase raises `Purchased`. It is not derived from `ApiKey`: Paddle redelivers a webhook for days, and an
API key rotated meanwhile would drop a paid purchase. Changing it drops the purchase of any checkout opened
before and paid after, so change it when no checkout is open.

### Paddle API key permissions

A Paddle API key carries a permission per entity, and a key without the one a call needs is refused that
call with a 403 `forbidden` even though the key is valid. PaySignal's calls need:

| Call | Permission |
|---|---|
| `CreateCheckoutAsync` | `transaction.write` |
| `GetPurchaseAsync` | `transaction.read`, which `transaction.write` includes |
| The webhook, for an approved refund Paddle doesn't mark `full` | `transaction.read` and `adjustment.read` |
| `CreatePortalSessionAsync` | `customer_portal_session.write` |
| `CancelSubscriptionAsync` | `subscription.read` and `subscription.write` |
| The admin area's Setup page | `notification_setting.read` |
| The admin area's Reconciliation page | `notification_setting.read`, `notification.read` |
| The admin area's Send test event page | `notification_setting.read`, `notification_simulation.write`, `notification_simulation.read` |

The 403 names the permission the call needed. The keys are made in the dashboard under Developer tools,
Authentication, one for the sandbox and one for live.

### Paddle notification destination

Paddle only calls the webhook for events a destination is explicitly subscribed to — an unsubscribed event
is never sent, not sent and refused, so nothing in this library or its log can catch the gap. Create one
destination per environment (Developer tools, Notifications), pointed at `{prefix}/webhook/paddle`, where
`{prefix}` is what the app passed to `MapPaySignal` (`paysignal` if it took the default), and subscribe it
to exactly:

| Event | Read as | Needed for |
|---|---|---|
| `transaction.completed` | `Purchased` or `Renewed` | Every checkout and every recurring charge |
| `subscription.updated` | `RenewalChanged` | A scheduled cancel or pause, its removal, and a pause or a failed payment — this is where switching renewal off actually shows up, potentially a year before `subscription.canceled` |
| `subscription.canceled` | `Ended` | The subscription terminating at the end of its term (or immediately, if cancelled that way) |
| `adjustment.created` | `ChargedBack`, `ChargebackReversed`, or `Refunded`, once the approved refunds on the transaction add up to what was paid | Chargebacks and their reversals, which arrive already approved; also a refund that a sandbox account completes instantly, with no separate approval step |
| `adjustment.updated` | `Refunded`, once the approved refunds on the transaction add up to what was paid | A refund becoming approved, when that is a separate step from its creation |

Subscribe to both `adjustment.created` and `adjustment.updated` even though a refund usually needs only one
of them: which one carries the approval depends on the account and, in test mode, is often immediate. The
reader in `PaddleEvents` treats the two identically and decides from the payload's own `status`, not from
which event delivered it, so there is no cost to having both checked.

**`Refunded` means the whole payment has been given back.** It is raised once the approved refunds on a
transaction, in one refund or several, add up to what the buyer paid: the transaction's grand total, tax
included. A refund Paddle marks `full` raises it at once. Paddle's dashboard takes an amount for a refund and
marks it `partial` even when the amount is the whole transaction, and the webhook carries neither the
transaction's total nor its other refunds, so for an approved refund not marked `full` the webhook reads the
transaction from Paddle with its adjustments, which needs `transaction.read` and `adjustment.read` (see
above). A refund that leaves part of the payment raises nothing, and its log line says so. A read Paddle
refuses, doesn't answer in time, or answers with no grand total fails the delivery: the webhook answers 500,
Paddle sends the event again, and the delivery log shows the attempt under its event. A transaction Paddle
doesn't find, as for the demo ids of an event its simulator sends, raises nothing, with that reason.

The copy button next to the destination's secret key is `WebhookSecret`.

## Admin area

An opt-in page for the app's staff at `{prefix}/admin`, mapped by the same `MapPaySignal` call: Pulse
(counts), Deliveries (the log), Reconciliation (the provider's account against the log), Setup (the
provider's webhook settings, live), and Send test event (a live simulated delivery). The page is embedded
in the package: the app writes no UI, and opens it in a new tab from a link in its own admin.

```csharp
builder.Services
    .AddPaySignal(builder.Configuration)
    .AddPaddle()
    .AddAdmin(admin => admin
        .AllowAccess(context => ValueTask.FromResult(IsStaff(context.User)))
        .TokenFrom("/authstack/refresh")              // only for an app that keeps its token in memory
        .UseDynamoDb("webhook-log")                   // using PaySignal.DynamoDb;
        .LinkTo("license", "/admin/licenses/{id}"));

app.MapPaySignal();   // also maps /paysignal/admin
```

- **`AllowAccess`** is the only access decision, run on every call the page makes to its API. It sees
  `HttpContext.User` as the app's own authentication set it; PaySignal keeps no session, cookie or key of
  its own. Nothing is mapped without it. Never "any signed-in user": the log spans every customer.
- **The page shell is served without `AllowAccess`**, to anyone who opens `{prefix}/admin`: it is code with no
  data, and it must load before it can ask the app who is signed in. It does show the PaySignal version, with
  the commit it was built from, and the `TokenFrom` URL. Everything the page shows past that comes from the API.
- **`AccessChecks.DevelopmentOnly`** is a ready-made `AllowAccess` for an app with no sign-in of its own,
  such as a local demo: a request from a loopback address, with no forwarded header (`Forwarded`,
  `X-Forwarded-For`, `X-Forwarded-Host`, `X-Forwarded-Proto`, `X-Real-IP`), to an app running in the
  Development environment. Loopback alone is not enough: a proxy on the same host (nginx, a sidecar) connects
  from loopback for every request from the internet, and nginx's default `proxy_pass` adds no forwarded
  header. Never deploy an app in Development with it.
- **`TokenFrom(url)`** is for an app that holds its access token in browser memory rather than a cookie.
  The page, a new tab with nothing in memory, POSTs to that same-origin URL, keeps the token from the
  answer (`accessToken` by default) and sends it as a bearer token. A cookie-based app leaves it out.
- **`UseDynamoDb(table)`** turns on the delivery log. Without a store the page still opens and says the
  log is off.

The page follows the app's path base: under `UsePathBase("/myapp")` it is at `/myapp/paysignal/admin`, and
its "Go to the app" link goes to `/myapp/`. The paths the app gives it are used as they are, so they include
the path base: `TokenFrom("/myapp/authstack/refresh")`, `LinkTo("license", "/myapp/admin/licenses/{id}")`.
So does a launcher on the app's own pages, such as `@paysignal/ui`'s `<paysignal-admin-open>`, which can't
see the path base: set its `href` to `/myapp/paysignal/admin`.

A call that changes something, which today is sending a test event, must be JSON (anything else is a 415)
and carry an `X-PaySignal-Admin` header (without it, a 400). The page sends both. A page on another origin
cannot send that header without the browser asking the app first, so a forged cross-site post never carries
it, unless the app's own CORS policy lets other origins send credentialed requests with any header.

### The Setup page

Checks this app's settings against the provider account, live, each time it is opened or told to check
again. It reads only (for Paddle, one `GET /notification-settings`, which needs `notification_setting.read`)
and stores nothing. For Paddle:

- the API key is set, and it and `ApiUrl` are for the same environment;
- `WebhookSecret` is set;
- `CheckoutSigningKey` is set, without which no checkout can start and no purchase is raised;
- a URL destination points at this app's webhook path, `{prefix}/webhook/paddle`: its path ends in it, on a
  segment boundary. Only the path is compared: behind a CDN or gateway the app may not see the host Paddle
  calls, and a gateway that strips a prefix, such as an API Gateway stage (`/prod/paysignal/webhook/paddle`),
  still matches. When none does, it lists where the account's destinations do point, which is how a mistyped
  path shows;
- for each destination that does: it is active, it receives real events (`traffic_source` is `platform`
  or `all`, not `simulation` only), it is subscribed to all five events PaySignal maps (the missing ones
  listed), it sends version 1 payloads, and whether it signs with this app's `WebhookSecret`. Events it is
  subscribed to that PaySignal does not map are listed as information: they arrive and are logged as
  ignored.

The destination that signs with this app's secret is the one its deliveries come from, and is listed
first. One account often has a destination per environment (local, pre), each with its own secret, so
another secret is expected on the others; it is a problem only when no destination has this app's.
Secrets are compared in constant time and never returned or shown. A refused or failed call is reported
on the page, with the permission it needed.

A provider takes part by implementing `IProviderSetupCheck` (`PaySignal.Setup`); `AddPaddle` registers
Paddle's.

### The delivery log

One entry per delivery *attempt*, written after the handlers run: a failed attempt and its retry are two
entries, and nothing is updated in place. An entry holds the provider, when it arrived, the outcome
(`accepted`, `ignored`, `rejected`, `unknown-provider` or `handler-failed`), the event's id, type and time,
the signal it raised, the payment's ids, each handler's outcome, and the app's records the handlers linked.
Ids and codes only, as in the log lines: never the body, a signature, an email or an amount. A handler's
failure is kept as its exception's type, never its message. A rejected delivery keeps no event id, since
its body is unverified and is not read.

A delivery that fails outside the handlers is kept as `handler-failed` too: when reading the event throws or
fails, as when a read from the provider it needs is refused, an app's own dispatcher throws, or the request is
cancelled while the event is read or its handlers run. Its detail names the exception's type, never its
message, and the entry keeps what was read before it: the event, the signal, the payment's ids and any links.
The exception then goes on to the host, which answers 500, and the provider redelivers.

A failed log write is logged as an error and never changes the webhook's answer: the provider must not
redeliver an event because the log failed. The write is made before the answer, not after it, since a host that
freezes once the response is sent, such as AWS Lambda, would lose it. So it gets 2 seconds, well inside the
time the provider waits for the answer, and is given up after that.

A body over `MaxWebhookBodyBytes` leaves no entry: it is refused before it is verified.

**The DynamoDB table** is the app's to create, in its own infrastructure: a running service should not
hold `dynamodb:CreateTable`. One table, no secondary indexes:

| | |
|---|---|
| Partition key | `pk`, string |
| Sort key | `sk`, string |
| Time to live | `expiresAt` |
| Billing | on demand suits it |

```ts
new dynamodb.Table(this, 'PaySignalLog', {
    tableName: 'myapp-paysignal-log',
    partitionKey: { name: 'pk', type: dynamodb.AttributeType.STRING },
    sortKey: { name: 'sk', type: dynamodb.AttributeType.STRING },
    billingMode: dynamodb.BillingMode.PAY_PER_REQUEST,
    timeToLiveAttribute: 'expiresAt',
});
```

The service needs `dynamodb:BatchWriteItem` and `dynamodb:Query` on it (CDK's `grantReadWriteData`
covers both). The store uses the app's registered `IAmazonDynamoDB`, so the app's region, credentials and
endpoint apply, or the SDK's default client when there is none.

Each entry is written whole under every key a filter reads it by — every delivery by month of arrival, each
provider's by month, and by event, transaction, subscription, customer, link type and linked record — so
every page of the log is one query. An event, transaction, subscription or customer id is the provider's
own, so its key names the provider too, and so does a filter on it: on the page, an id from a row filters
under that row's provider, and one typed in under the provider the app calls by default. A link names the
app's own record, so its keys name no provider. A purchase carrying an event, transaction, subscription
and customer id and one link is eight small items. Entries expire after 90 days
(`dynamo => dynamo.Retention = …` to change it). `dynamo => dynamo.CreateTableIfMissing = true` creates the
table on first use, for local development only.

An item the store cannot read an entry from, such as one written by a newer version before a rollback, is
skipped with a warning that names its keys, rather than failing every page whose window holds it.

`UseInMemoryLog()` keeps the log in the process instead, for tests and trying the page out; it is lost on
restart. An app can supply its own store with `UseLog(services => new MyLog(…))`, implementing
`IWebhookLog` (write) and `IWebhookLogReader` (read). Its reader answers every `DeliveryFilterKind`:
Reconciliation reads one provider's deliveries (`DeliveryFilter.ByProvider`), and an id filter names its
provider. A store that keeps entries in a list can answer with `DeliveryFilter.Matches`.

**Unauthenticated requests write entries too**: a rejected or misaddressed delivery is exactly what the
log is for. Anyone who can reach the webhook URL can therefore add entries; the time to live bounds the
table, and a flood is for the app's rate limiting or WAF.

### Linking deliveries to the app's records

A handler can name the record it touched, so the log can list every delivery for that record:

```csharp
public sealed class GrantAccess(IWebhookDelivery delivery, Licenses licenses) : IPaymentHandler<Purchased>
{
    public async Task HandleAsync(Purchased signal, CancellationToken cancellationToken)
    {
        var license = await licenses.GrantAsync(signal, cancellationToken);
        delivery.Link("license", license.Number);
    }
}
```

The type is a short lowercase token and the id is the app's own; PaySignal interprets neither. The page
filters by either (every licence-linked delivery, or this licence's), and `LinkTo(type, "/path/{id}")` gives
a type a page in the app to open. At most 10 links a delivery; more are left out with a warning rather
than failing the handler. Without a log, linking does nothing.

The links are made while the handlers run, so they reach the log only with the default dispatcher, which
runs the handlers inside the webhook request. An app whose own `ISignalDispatcher` queues the signal logs
the delivery with no handler outcomes and no links.

### The Reconciliation page

The incident this admin area exists for, caught automatically: the provider's own account against this
app's delivery log, over the last 7 days, live. Needs a log (see above); without one the page says so. For
Paddle: `GET /events` (which events happened, `notification.read`) and `GET /notifications` (what it says
it sent this app's destination — the one matching this app's `WebhookSecret`, the same match Setup uses).
Four things are flagged:

- an event that happened but no notification for it was ever sent to this app's destination — usually,
  the destination is not subscribed to that event type;
- a notification the provider marked delivered with no matching entry in the log — it went somewhere else,
  or never reached this app, which is the actual incident that started this feature;
- a delivery that arrived and was rejected, straight from the log (a bad secret or a stale timestamp,
  most often);
- a delivery that arrived and raised a signal, but a handler failed, also straight from the log; and one that
  failed outside the handlers, with the entry's detail.

An event or a notification within the last five minutes is not flagged yet — ordinary delivery lag, not a
mismatch.

It compares only what it read, and says when that was not everything. The log is read for Paddle's own
deliveries, under their own key, so another provider's deliveries, or junk posted to a provider name that
does not exist, take none of its pages. When Paddle's deliveries in the window fill more than one read, it
compares only what Paddle delivered after the oldest entry it read. Paddle's events and notifications are
read newest first, 2,000 of each at most. When the notifications are cut there, events are checked for having
been sent only back to the oldest notification read; when the events are, only the newest 2,000 are checked.
Each cut is a warning, and the page then shows the report as incomplete rather than all clear.

When more than one destination signs with this app's secret, or none does, reconciliation cannot
tell which one is this app's and says to fix Setup first, the same way Setup itself would already be
flagging it. A provider takes part by implementing `IProviderReconciliationCheck` (`PaySignal.Reconciliation`);
`AddPaddle` registers Paddle's.

### The Pulse page

Counts, not money — the provider's own dashboard already covers revenue; Pulse exists for what that
dashboard cannot show, the gap Reconciliation catches. Reads the log only: deliveries per day for the last
two weeks, by UTC day (by outcome and by signal), the time since the last delivery of any kind, and how long
delivery takes after the provider says an event happened. That lag is a median and a 95th percentile over
each event's first attempt in the window, so a retry after a handler failed, or a replay from the provider's
dashboard, hours later, does not read as hours of lag (a replay of an event older than the window still
does); a rejected or unknown-provider entry carries no time to compare.
A log large enough to fill this page in one pass shows a note that the counts are a lower bound rather than
reading it in full. Deliveries and Reconciliation show times in the reader's own zone, and name it.

### Sending a test event

Fires a real, provider-generated event at this app's own destination and waits briefly for the provider's
own verdict on the delivery — the manual end-to-end check from the incident this admin area exists for,
automated. For Paddle: creates a notification simulation
(`POST /simulations`, `notification_simulation.write`), runs it
(`POST /simulations/{id}/runs`, same permission), and polls its result
(`GET /simulations/{id}/runs/{id}/events`, `notification_simulation.read`) for up to 10 seconds. The
simulated payload is the provider's own demo data, not this app's, so it usually arrives and is logged as
`ignored` rather than raising a signal: this proves delivery and verification work, not the business logic
behind a real purchase. When the log is on and the event carries an id, the page offers to open it straight
on Deliveries. Paddle out of reach before the event is sent says so, as a result rather than an error; out of
reach once it was sent, while its result is polled, the page says it was sent and to check Deliveries rather
than send another, since a retry sends a second one. A provider takes part by implementing
`IProviderTestEventSender` (`PaySignal.TestEvents`); `AddPaddle` registers Paddle's.

## Logging

PaySignal logs through `ILogger`, and every webhook delivery leaves at least one line, so a run can be read
from the log alone. It logs ids and codes: never the body, a signature, an email or an amount.

| Level | Line | When |
|---|---|---|
| Information | `paddle webhook accepted, no signal raised: transaction.completed evt_… : why` | The event verified but raises nothing: not an event PaySignal maps, missing what its signal needs, a transaction that is not a signed checkout of the app's (its origin, which it names, is not `web` or `api`; its `custom_data` carries no `signature`, or one that does not verify; or `CheckoutSigningKey` is not set), or an approved refund that gives back part of its transaction, or whose transaction Paddle doesn't find. The line names the event and says which, with the refund's and the transaction's ids and never an amount. |
| Information | `paddle Purchased evt_… txn=… sub=…: MyHandler applied.` | A handler ran without throwing. One line per handler. |
| Information | `paddle Purchased evt_… txn=… sub=…: no handler is registered for it.` | A signal was raised and the app registered nothing for it. |
| Error | `paddle Purchased evt_… txn=… sub=…: MyHandler failed.`, with the exception | A handler threw, a timeout of its own included. The handlers after it still run. The webhook answers 500 and Paddle redelivers. |
| Error | `paddle webhook evt_… failed: HttpRequestException was thrown while the delivery was read or dispatched, so the provider will deliver it again.`, with the exception | Reading the event or an app's own dispatcher threw, or a read the event needed failed, as when Paddle refuses the read of a refunded transaction (`PaySignalException`, whose message names the permission on a 403). The delivery is logged as `handler-failed`, and the exception goes on to the host, which answers 500. With no event read yet, there is no `evt_…`. |
| Warning | `paddle webhook evt_… failed: The request was cancelled before the delivery finished, so the provider will deliver it again.`, with the exception | The request was cancelled while the event was read, as during a refund's read of its transaction, or while the handlers ran, as when the provider hangs up. No handler runs after it. The delivery is logged as `handler-failed`. |
| Warning | `Rejected paddle webhook (Mismatch): …` | Verification failed. The reason is `SecretNotConfigured`, `NoSignature`, `Malformed`, `Stale` or `Mismatch`. |
| Warning | `Webhook addressed to stripe, which is not a registered provider.` | The route named a provider that is not registered. |
| Warning | `Refused a paddle webhook larger than MaxWebhookBodyBytes (262144 bytes), not read in full or verified.` | The body was over the limit. The route answers 413, and the delivery log has no entry for it. |
| Error | `Could not write the paddle delivery of evt_… to the delivery log. The webhook's answer is unchanged.`, with the exception | The delivery log's store failed. Only with the admin area's log on. |
| Error | `Gave up writing the paddle delivery of evt_… to the delivery log after 2 seconds. The webhook's answer is unchanged.`, with the exception | The delivery log's store took longer than 2 seconds. Only with the admin area's log on. |
| Warning | `A handler linked more than 10 records to one delivery; license L-… is left out of the delivery log.` | A handler called `IWebhookDelivery.Link` past the cap. |
| Warning | `Skipped a delivery log item in myapp-paysignal-log that holds no entry this version can read (all#2026-11, 2026-11-06T…#…).` | The DynamoDB store read an item it cannot read an entry from, such as one a newer version wrote before a rollback. The admin page leaves it out and shows the rest. |

`evt_…` is Paddle's event id, the one in its notification log, so a line here matches a delivery there. A
provider that verifies an event but has nothing to raise returns `WebhookOutcome.Ignored(reason)`, and the
reason is what the first line prints. One whose read fails once it knows the event, such as a call to its own
API, returns `WebhookOutcome.Failed(exception)` named with `WithEvent`: the delivery is logged as failed under
that event, and the exception goes on to the host. An exception the provider throws instead is logged with no
event.

The calls the app makes to the provider are not logged: a refusal throws `PaySignalException`, and the app
decides where that goes. Its message names the host called (`sandbox-api.paddle.com` or `api.paddle.com`),
Paddle's status and its reply, cut at 2 KB. On a 403 it names the permission the call needed. On a 401 or 403 it also says when the key and the host are
for different environments (a `pdl_sdbx_` key against the live API, or a live key against the sandbox), which Paddle
reports as the same refusal as a key without the permission. It never repeats the key. A call Paddle doesn't answer
within 10 seconds throws `HttpClient`'s `TaskCanceledException` instead.

## Build

```
dotnet build PaySignal.sln -c Release
dotnet test  PaySignal.sln -c Release
dotnet pack  src/PaySignal/PaySignal.csproj -c Release -o nupkg
dotnet pack  src/PaySignal.DynamoDb/PaySignal.DynamoDb.csproj -c Release -o nupkg
```

The DynamoDB store's tests run against DynamoDB Local at `DYNAMODB_URL` (http://localhost:8000 by
default) and skip when it is not reachable, except in CI, where CI starts one and a missing one fails the
build. Each test uses a table of its own and drops it afterwards.

This repo keeps two frozen copies of files made in the other repos, so its CI needs neither:

| Copy | Made from | Refreshed by |
|---|---|---|
| `src/PaySignal/Admin/wwwroot`, the admin page | `@paysignal/ui`'s admin bundle, built in `paysignal-ui` | `npm run build:admin` there |
| `test/fixtures`, real provider payloads, recorded in the sandbox and scrubbed, each beside the signal it raises (`PaddleFixtureTests`) | `spec/fixtures` in `paysignal/paysignal`, which says what each fixture is and how it was made | `node run.mjs dotnet fixtures` from that repo's folder |

Don't edit either copy here. Change its source, commit it there, run the command, and commit the refreshed copy
here. Each copy carries a stamp, `frozen-copy.json`, written by that command: the source's commit it came from,
and a SHA-256 of the copy's files. `FrozenCopyTests` fails when a copy doesn't match its stamp, as after an edit
made by hand, and in CI when the commit ends in `-dirty`, as when the copy was made from changes not committed in
its source. `node run.mjs all test` in `paysignal/paysignal` compares each copy with its source, the admin page
with a fresh build of it, so a copy left behind its source fails there.

The version is set in `src/PaySignal/PaySignal.csproj`, and `PaySignal.DynamoDb` keeps in step with it. It
is `0.x`: the interface has been drawn from one provider and is not settled. Not published yet.

## Contract

The webhook route's status codes, the per-provider signature checks, which events raise which signal, the
signals' JSON, and the two JSON shapes `paysignal-ui` expects from the app are specified in `spec/openapi.yaml`
in `paysignal/paysignal`. The tests check this SDK against it: `PaddleFixtureTests` compares the JSON of each
signal a recorded payload raises with the one the fixture records, which that repo's CI validates against the
spec, and `PaymentSignalJsonTests` and `CheckoutSessionTests` hold each shape in the spec's names.

The admin page's JSON API is not in the spec. It is a contract between this repo and `paysignal-ui`, which
builds the page, changed in both together.

## License

[MIT](LICENSE)
