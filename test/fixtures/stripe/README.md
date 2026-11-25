# Stripe fixtures

Recorded in a Stripe sandbox on 2026-11-25 (UTC), in test mode, on API
version `2026-11-18.endive`, then scrubbed (see
[`../README.md`](../README.md)). The webhook bodies are the events as
`stripe listen` forwarded them to a local endpoint, which delivers the same
signed snapshot events an endpoint gets. The reads are the replies to the
calls an SDK makes to read them, made the same day with the same version.

The checkouts were created as an SDK's create-checkout creates them, with
`subject`, `item`, an app data key and a `signature` in the session's
`metadata`, and paid through the Stripe CLI's checkout confirmation with
test cards, except `trial-no-card`, which was completed on Stripe's hosted
page. The renewal came from a test clock advanced a month. Refunds,
cancellations and dispute outcomes were made through the API: a dispute
comes from the test card that always disputes, and is won or lost by the
evidence text Stripe's test mode reads.

"Raises" is what the SDKs do today; it is in the `.signal.json` or
`.lookup.json` beside each payload. A session raises `Purchased` only when
its metadata's signature verifies for a price it bought. The signatures here
were made with a recording key over the real subject, so none verifies once
the subject is scrubbed, and every recorded checkout raises nothing as it
stands. The SDK's tests sign them with a key of their own, to check what a
signed one raises.

## Webhooks

| Case | Event | How it was made | Raises |
|---|---|---|---|
| `checkout-session-completed-one-off` | `checkout.session.completed`, `mode: payment`, `paid` | A one-time price, paid by card | nothing as recorded; a signed one, `Purchased` |
| `checkout-session-completed-subscription` | `checkout.session.completed`, `mode: subscription`, `paid` | A monthly price, paid by card, for a customer on a test clock | the same |
| `checkout-session-completed-trial` | `checkout.session.completed`, `mode: subscription`, `paid` | A 7-day trial of the monthly price, card collected. Stripe reports it `paid`, with a total of 0 | the same |
| `checkout-session-completed-trial-no-card` | `checkout.session.completed`, `mode: subscription`, `paid` | A 14-day trial with `payment_method_collection: if_required`, completed with an email only, on the hosted page. Still `paid` | the same |
| `checkout-session-completed-free-one-off` | `checkout.session.completed`, `mode: payment`, `paid` | The one-time price with a 100% coupon: `paid`, a total of 0, no payment intent | the same |
| `checkout-session-completed-free-subscription` | `checkout.session.completed`, `mode: subscription`, `paid` | The monthly price with a 100% coupon | the same |
| `checkout-session-completed-unpaid` | `checkout.session.completed`, `mode: payment`, `unpaid` | The one-time price paid by US bank account (ACH), which settles later | nothing: it waits for its async event, and isn't read |
| `checkout-session-async-payment-succeeded` | `checkout.session.async_payment_succeeded` | The same session once its microdeposits were verified and the debit settled | nothing as recorded; a signed one, `Purchased` |
| `invoice-paid-subscription-create` | `invoice.paid`, `billing_reason: subscription_create` | The test-clock subscription's first invoice | nothing: its checkout raised `Purchased` |
| `invoice-paid-subscription-cycle` | `invoice.paid`, `billing_reason: subscription_cycle` | Its renewal, after the test clock was advanced 32 days | `Renewed` |
| `customer-subscription-updated-cancel-at-period-end` | `customer.subscription.updated`, `cancel_at_period_end: true` | Set through the API, as the customer portal sets it | `RenewalChanged`, not renewing |
| `customer-subscription-updated-cancellation-withdrawn` | `customer.subscription.updated`, `cancel_at_period_end: false` | The cancellation withdrawn | `RenewalChanged`, renewing |
| `customer-subscription-updated-metadata` | `customer.subscription.updated` | A metadata change, unrelated to renewal | `RenewalChanged`, renewing |
| `customer-subscription-updated-renewed` | `customer.subscription.updated` | The period moving on at the renewal | `RenewalChanged`, renewing |
| `customer-subscription-created` | `customer.subscription.created` | The test-clock subscription's creation | nothing: not an event PaySignal maps |
| `customer-subscription-deleted` | `customer.subscription.deleted` | The 7-day trial, cancelled at once through the API | `Ended` |
| `charge-refunded-one-off` | `charge.refunded`, `refunded: true` | The one-off, refunded in full | `Refunded`, naming the session, found by its payment intent |
| `charge-refunded-one-off-part` | `charge.refunded`, `refunded: false` | Another one-off, $20 of $50 refunded | nothing: part of the payment, and nothing is read |
| `charge-refunded-one-off-rest` | `charge.refunded`, `refunded: true` | The same one-off's other $30 refunded | `Refunded`, naming the newer refund |
| `charge-refunded-subscription-part` | `charge.refunded`, `refunded: false` | $5 of the test-clock subscription's first payment refunded | nothing |
| `charge-refunded-renewal` | `charge.refunded`, `refunded: true` | The renewal, refunded in full | `Refunded`, naming the renewal's invoice, found through the invoice payments |
| `charge-dispute-funds-withdrawn-one-off` | `charge.dispute.funds_withdrawn` | A one-off paid with the card that always disputes | `ChargedBack` |
| `charge-dispute-funds-withdrawn-subscription` | `charge.dispute.funds_withdrawn` | A subscription's first payment with the same card | `ChargedBack`, naming the checkout, found through its first invoice and the subscription |
| `charge-dispute-funds-reinstated-subscription` | `charge.dispute.funds_reinstated` | That dispute won, with the winning evidence text | `ChargebackReversed` |
| `charge-dispute-closed` | `charge.dispute.closed`, `lost` | The one-off's dispute lost, with the losing evidence text | nothing: not an event PaySignal maps |

## Reads

| Case | Request | Read for |
|---|---|---|
| `get-checkout-session-one-off`, `-subscription`, `-trial`, `-trial-no-card`, `-free-one-off`, `-free-subscription`, `-bank-debit` | `GET /v1/checkout/sessions/{id}?expand[]=line_items&expand[]=invoice` | The purchase webhooks above, and a purchase lookup: completed, and no purchase as recorded |
| `get-checkout-session-open` | The same | A session not yet paid, read while it was open: not completed |
| `list-refunds-one-off`, `-one-off-rest`, `-renewal` | `GET /v1/refunds?charge={id}&limit=1` | A full refund's id: the newest on its charge |
| `list-checkout-sessions-one-off`, `-one-off-rest`, `-dispute-one-off` | `GET /v1/checkout/sessions?payment_intent={id}` | The session of a one-time payment |
| `list-checkout-sessions-empty` | The same | A subscription's payment, which no session names: the renewal's and the disputed first payment's |
| `list-invoice-payments-renewal`, `-dispute-subscription` | `GET /v1/invoice_payments?payment[type]=payment_intent&payment[payment_intent]={id}&expand[]=data.invoice` | The invoice a subscription's payment paid |
| `list-checkout-sessions-dispute-subscription` | `GET /v1/checkout/sessions?subscription={id}` | The checkout that paid a subscription's first invoice |

Each read was made after the run, so a session or an invoice shows its state
then: the subscriptions have since renewed, been cancelled or been refunded.
What the SDK takes from them doesn't change: a session's prices, and the
period its first invoice paid for.
