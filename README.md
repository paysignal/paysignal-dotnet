# PaySignal for .NET

A payment layer for ASP.NET Core apps. When a payment happens, your app is told: PaySignal verifies the
provider's webhook, turns it into a neutral signal, and calls your handlers. It also makes the four calls an
app needs to the provider: start a checkout, open the customer portal, read a transaction, cancel a
subscription.

**It stores nothing.** No event log, no subscription state, no dedupe. The app records what it wants; the
library logs ids and codes only.

Paddle is supported. Stripe is planned. The browser side is [`@paysignal/ui`](https://github.com/paysignal/paysignal-ui).

## Package

One package, `PaySignal`, for net8.0 and later:

| Namespace | What it is |
|---|---|
| `PaySignal` | The signals, the handler and provider interfaces, the dispatcher, `IPaySignal` |
| `PaySignal.AspNetCore` | `MapPaySignal`, the webhook route, and `WebhookRequestReader` for apps that mount the receiver themselves |
| `PaySignal.Paddle` | `PaddleProvider`, the only code that names Paddle |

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
        // signal.Subject and signal.Plan are the values you sent with the checkout.
        // signal.Refs holds the provider's transaction, subscription and customer ids.
        return Task.CompletedTask;
    }
}
```

The signals are `Purchased`, `Renewed`, `RenewalChanged`, `Ended`, `Refunded`, `ChargedBack` and
`ChargebackReversed`. Only `Purchased` carries the subject and plan; the rest identify the payment by
`Refs`, and the app looks the rest up in its own records.

**A handler that throws makes the webhook answer non-2xx, so the provider redelivers the event and every
handler for it runs again.** Set state from the signal rather than incrementing it, and queue slow work.

The provider calls go through `IPaySignal`. They are services, not routes: who may buy, and whether a
transaction belongs to the caller, are the app's checks, made before it calls.

```csharp
// The subject is your own opaque id for the buyer, never an email address: the provider keeps it.
var session = await paySignal.CreateCheckoutAsync(
    new CheckoutRequest(priceId, userId, "pro"), cancellationToken: ct);
```

## Configuration

```json
{
  "PaySignal": {
    "Provider": "paddle",
    "Paddle": {
      "ApiUrl": "https://api.paddle.com",
      "ApiKey": "…",
      "WebhookSecret": "…"
    }
  }
}
```

`Provider` is needed only once more than one is registered. `ApiUrl` is `https://sandbox-api.paddle.com`
for the sandbox. `AddPaddle(section)` reads the settings from another section for an app that already keeps
them elsewhere.

### Paddle API key permissions

A Paddle API key carries a permission per entity, and a key without the one a call needs is refused that
call with a 403 `forbidden` even though the key is valid. PaySignal's calls need:

| Call | Permission |
|---|---|
| `CreateCheckoutAsync` | `transaction.write` |
| `GetPurchaseAsync` | `transaction.read`, which `transaction.write` includes |
| `CreatePortalSessionAsync` | `customer_portal_session.write` |
| `CancelSubscriptionAsync` | `subscription.read` and `subscription.write` |

The 403 names the permission the call needed. The keys are made in the dashboard under Developer tools,
Authentication, one for the sandbox and one for live.

## Logging

PaySignal logs through `ILogger`, and every webhook delivery leaves at least one line, so a run can be read
from the log alone. It logs ids and codes: never the body, a signature, an email or an amount.

| Level | Line | When |
|---|---|---|
| Information | `paddle webhook accepted, no signal raised: transaction.completed evt_… : why` | The event verified but raises nothing: not an event PaySignal maps, or missing what its signal needs. The line names the event and says which. |
| Information | `paddle Purchased evt_… txn=… sub=…: MyHandler applied.` | A handler ran without throwing. One line per handler. |
| Information | `paddle Purchased evt_… txn=… sub=…: no handler is registered for it.` | A signal was raised and the app registered nothing for it. |
| Error | `paddle Purchased evt_… txn=… sub=…: MyHandler failed.`, with the exception | A handler threw. The webhook answers 500 and Paddle redelivers. |
| Warning | `Rejected paddle webhook (Mismatch): …` | Verification failed. The reason is `SecretNotConfigured`, `NoSignature`, `Malformed`, `Stale` or `Mismatch`. |
| Warning | `Webhook addressed to stripe, which is not a registered provider.` | The route named a provider that is not registered. |

`evt_…` is Paddle's event id, the one in its notification log, so a line here matches a delivery there. A
provider that verifies an event but has nothing to raise returns `WebhookOutcome.Ignored(reason)`, and the
reason is what the first line prints.

The calls the app makes to the provider are not logged: a refusal throws `PaySignalException`, and the app
decides where that goes. Its message names the host called (`sandbox-api.paddle.com` or `api.paddle.com`),
Paddle's status and its reply. On a 403 it names the permission the call needed. On a 401 or 403 it also says when the key and the host are
for different environments (a `pdl_sdbx_` key against the live API, or a live key against the sandbox), which Paddle
reports as the same refusal as a key without the permission. It never repeats the key.

## Build

```
dotnet build PaySignal.sln -c Release
dotnet test  PaySignal.sln -c Release
dotnet pack  src/PaySignal/PaySignal.csproj -c Release -o nupkg
```

The version is set in `src/PaySignal/PaySignal.csproj`. It is `0.x`: the interface has been drawn from one
provider and is not settled. Not published yet.

## Contract

The webhook route's status codes, the per-provider signature checks, which events raise which signal, and
the two JSON shapes `paysignal-ui` expects from the app are specified in `openapi.yaml` in
`paysignal/paysignal-spec`.

## License

[MIT](LICENSE)
