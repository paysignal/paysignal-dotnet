# Paddle fixtures

Recorded in Paddle's sandbox on 2026-11-05 and 2026-11-06 (UTC), against one app's checkout, then scrubbed
(see [`../README.md`](../README.md)). The webhook bodies are the payloads Paddle delivered to the app's
notification destination, read back through Paddle's notifications API, or, for the simulated ones, from the
simulator's record of what it sent. The edited one is a recorded payload with one field changed by hand. The reads are the replies to `GET /transactions/{id}`, one of them with `?include=adjustments`. All of them come from two subscriptions on one test customer:

- `sub_01m6pwn4gza4r30f330zsfe54z`, bought through the app's checkout, then renewed, cancelled and
  un-cancelled, given a new card, refunded from the dashboard, moved to another price and paused
- `sub_01m6px65d1ddjx8twyscxwwhg8`, bought from a checkout opened in the browser, then cancelled at once

"Raises" is what the SDKs do today; it is in the `.signal.json` or `.lookup.json` beside each payload. A
transaction raises `Purchased` only when its origin is a checkout's (`web` or `api`) and its custom data carries the
signature the SDK stamps on a checkout, for a price it bought. Every transaction here was made before checkouts were
signed, so none raises one as recorded. The SDK's tests sign them the way a checkout is signed now, to check the rest.

## Webhooks

| Case | Event | How it was made | Raises |
|---|---|---|---|
| `transaction-completed-api` | `transaction.completed`, origin `api` | A checkout the app created through the API, paid in Paddle's overlay with a test card. Made before checkouts were signed, so its custom data carries no `signature` | nothing |
| `transaction-completed-web` | `transaction.completed`, origin `web` | A checkout opened from Paddle.js in the browser, with the page's client token and the custom data set in the browser (plan `enterprise`, for the price the other checkout bought as `professional`) | nothing: no `signature` |
| `transaction-completed-subscription-recurring` | `transaction.completed`, origin `subscription_recurring` | The renewal charge, after the subscription's next billing date was moved forward through the API | `Renewed` |
| `transaction-completed-subscription-payment-method-change` | `transaction.completed`, origin `subscription_payment_method_change` | A card change in Paddle's customer portal: a transaction of zero that carries the subscription's custom data | nothing: not a checkout's origin |
| `transaction-completed-subscription-update` | `transaction.completed`, origin `subscription_update` | A change to another price through the API, prorated and charged at once. It carries the subscription's custom data, with the plan it was bought as | nothing: not a checkout's origin |
| `subscription-updated-renewing` | `subscription.updated`, status `active`, no `scheduled_change` | A scheduled cancellation withdrawn in the customer portal | `RenewalChanged`, renewing |
| `subscription-updated-cancel-scheduled` | `subscription.updated`, status `active`, `scheduled_change` `cancel` | Cancel at the end of the period, in the customer portal | `RenewalChanged`, not renewing |
| `subscription-updated-canceled` | `subscription.updated`, status `canceled`, no `scheduled_change` | Cancelled at once from Paddle's dashboard. Paddle sends it at the same instant as `subscription.canceled` | `RenewalChanged`, not renewing |
| `subscription-updated-paused` | `subscription.updated`, status `paused` | Paused at once through the API | `RenewalChanged`, not renewing |
| `edited-subscription-updated-past-due` | `subscription.updated`, status `past_due` | Not recorded: `subscription-updated-paused` with `data.status` changed by hand to `past_due`, and nothing else, since the sandbox run made no failed payment | `RenewalChanged`, not renewing |
| `subscription-canceled` | `subscription.canceled` | The cancellation above | `Ended` |
| `adjustment-created-refund-pending` | `adjustment.created`, `refund`, `pending_approval` | A full refund made in Paddle's dashboard. Paddle marks it type `partial` | nothing: not approved yet |
| `adjustment-updated-refund-approved` | `adjustment.updated`, `refund`, `approved` | The same refund, approved a minute later, still type `partial`. Its `.reads.json` names the read of its transaction, `get-transaction-refunded` | `Refunded`: the read shows the approved refunds adding up to the transaction's grand total |
| `simulated-adjustment-created-chargeback` | `adjustment.created`, `chargeback`, `approved` | Paddle's webhook simulator, since the sandbox can't make a chargeback: its demo adjustment with `action`, `status` `approved`, `type` `full` and the ids of the `api` purchase set | `ChargedBack` |
| `simulated-adjustment-created-chargeback-reverse` | `adjustment.created`, `chargeback_reverse`, `approved` | The simulator again, set the same way, with an adjustment id of its own | `ChargebackReversed` |

The simulated payloads keep the simulator's own ids (`ntfsimevt_…`, `ntfsimntf_…`) and its demo amounts and
items, which don't match the purchase they name. The edited payload keeps every id of the one it was made from,
its `event_id` included, and its `paused_at`, which a subscription that is only past due wouldn't have.

## Reads

| Case | Transaction | Returns |
|---|---|---|
| `get-transaction-paid` | The `subscription_update` transaction above, read while `paid`: Paddle has taken payment, and `completed` follows about a second later | completed, and no purchase: not a checkout's origin |
| `get-transaction-completed` | The same transaction a second later, `completed` | completed, and no purchase, for the same reason |
| `get-transaction-refunded` | The `api` purchase, read with `?include=adjustments` on 2026-11-06, after the dashboard refund above was approved: one approved refund of type `partial`, whose total is the transaction's grand total | completed, and no purchase: made before checkouts were signed |
