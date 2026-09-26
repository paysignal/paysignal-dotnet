# PaySignal for .NET

A payment layer for ASP.NET Core apps. When a payment happens, your app is told: PaySignal verifies the
provider's webhook, turns it into a neutral signal, and calls your handlers. It also makes the four calls an
app needs to the provider: start a checkout, open the customer portal, read a transaction, cancel a
subscription.

**It stores nothing.** No event log, no subscription state, no dedupe. The app records what it wants; the
library logs ids and codes only.

Paddle is supported. Stripe is planned. The browser side is [`@paysignal/ui`](https://github.com/paysignaldev/paysignal-ui).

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
`paysignaldev/paysignal-spec`.

## License

[MIT](LICENSE)
