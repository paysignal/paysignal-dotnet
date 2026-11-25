# Recorded provider payloads

Real payloads, recorded in each provider's sandbox and scrubbed, each beside the outcome a PaySignal SDK
gives for it. They are language-neutral: an SDK in any language reads the same files and must give the same
outcomes. Hand-written payloads can only check the fields their author knew of; these check that an SDK reads
what the provider actually sends.

The outcomes are what the SDKs do today. When a change to the spec changes what an event raises, the outcome
file beside it changes in the same pull request.

## Layout

```
fixtures/
├── paddle/
│   ├── README.md                       ← each case: what it is, how it was made, what it raises
│   ├── webhook/
│   │   ├── <case>.json                 ← the webhook body, as the provider delivered it
│   │   ├── <case>.signal.json          ← the signal it raises, or "ignored"
│   │   └── <case>.reads.json           ← the API reads it needs, when it needs any
│   └── api/
│       ├── <case>.json                 ← the provider's reply to an API read
│       └── <case>.lookup.json          ← what the SDK's purchase lookup returns for it
└── stripe/                             ← the same layout
```

- **`.signal.json`** is a `Signal` as `openapi.yaml` names it (`signal`, `provider`, `refs`, `eventId`,
  `occurredAt`, and each signal's own fields), the JSON an SDK writes for the signal, or the JSON string
  `"ignored"` for a webhook that raises nothing. Every `refs` field is written out, `null` when absent. Times
  compare by instant, so `2026-11-05T22:18:17.421625Z` and `2026-11-05T22:18:17.4216250Z` are the same.
- **`.reads.json`** names the reads an SDK makes from the provider's API to
  read the webhook, each with the recorded read in `api/` that answers it:
  `{ "GET /transactions/txn_…?include=adjustments": "<read case>" }`. The
  request is the method, then the path under the provider's API with its
  query string, unescaped, as `GET
  /v1/checkout/sessions/cs_…?expand[]=line_items&expand[]=invoice`. A case
  without the file makes no read. The reads are listed in the order an SDK
  makes them. An SDK's test answers each read a case names with its recorded
  reply, and fails on any other call, and on a named read that isn't made.
- **`.lookup.json`** is `{ "completed": …, "purchased": … }`, beside each
  recorded reply that a purchase lookup reads (Paddle's transactions,
  Stripe's `get-checkout-session-` cases): whether the provider has taken
  payment and set up what it bought, such as the subscription, so that
  `purchased` carries everything the webhook's `Purchased` will; and the
  `Purchased` signal read from it (with `eventId` and `occurredAt` null,
  since nothing was delivered), or `null` for one that did not come from one
  of the app's checkouts. Another reply in `api/` answers a webhook's read
  only, and is named by a `.reads.json`.
- A case name starting with `simulated-` was sent by the provider's webhook simulator, for an event its sandbox
  can't make. The provider's README says how each was made.
- A case name starting with `edited-` is a recorded payload with one field changed by hand, for a state the
  sandbox run didn't reach. The provider's README names the payload it came from and the field.

## Scrubbing

The payloads are scrubbed before they are committed, by `scripts/scrub-fixtures.mjs`, which writes them here
from the raw files:

```
node scripts/scrub-fixtures.mjs paddle <folder of raw payloads>
node scripts/scrub-fixtures.mjs stripe <folder of raw payloads>
```

It replaces each value that points at a person with a made-up value derived from it, so the same real id gets
the same made-up id in every file and the payloads still agree with each other:

| What | Becomes |
|---|---|
| The buyer's ids: customer, address, business, saved payment method (Paddle `ctm_`, `add_`, `biz_`, `paymtd_`; Stripe `cus_`, `pm_`, `mandate_`, a tax id's `txi_`, and a legacy saved card's, bank account's or source's `card_`, `ba_`, `src_`, under any key) and the processor's ids for the card | An id of the same form containing `scrub`, such as `ctm_01scrub…`, `cus_scrub…` or `00000000-0000-4000-8000-…` |
| The card: holder's name, last four digits, expiry, its fingerprint, and the card network's numbers for a charge (Stripe's `network_transaction_id` and acquirer `reference`) | `scrubbed`, `0000`, 12/2030, and a made-up value starting `scrub` |
| A name, an address, a phone number or an email address, wherever the provider puts one (Stripe's `billing_details`, `customer_details`, an invoice's `customer_*` fields, a dispute's `evidence`) | `scrubbed`, `00000`, `null`, `buyer@example.com` |
| Everything inside an object that stands for the buyer: a Stripe Customer, a tax id, and a legacy saved card, bank account or Source, nested objects too | As in the other rows: a `name` or `value` anywhere inside becomes `scrubbed` |
| Bank details: an account number or IBAN, a SEPA mandate's reference, and a refund account's holder, number, IBAN and address (Stripe's legacy bank accounts and Sources) | `scrubbed`, `00000`, `null` |
| A business's name and the buyer's tax ids: each one's number and the name and address its verification found (Stripe's `business_name` and `individual_name`, and `value`, `verified_name` and `verified_address` in `tax_ids` and `customer_tax_ids`, a list's `data` too) | `scrubbed` |
| The app's custom data (Paddle's `custom_data`, Stripe's `metadata`): the `subject`, Stripe's `client_reference_id`, which repeats it, and any value shaped like an id | `scrub-subject-…`, or an id of the same form. Words, such as the item, are kept |
| URLs | `https://checkout.example.com/?_ptxn=<transaction>` for a checkout link, `https://example.com/scrubbed` for any other |

Ids of the payment itself (transactions, sessions, invoices, charges,
payment intents, subscriptions, adjustments, refunds, disputes, events,
prices, products) are kept: they name nobody.

A `signature` in the custom data, which an SDK stamps on its checkouts, is kept as it is. It was made with the
app's own key over the real subject, so it no longer verifies once the subject is scrubbed, and a recorded
checkout raises nothing as it stands. An SDK's tests sign a recorded checkout themselves, with a key of their own,
to check what a signed one raises.

## Checks

`node run.mjs spec fixtures` checks that no fixture still holds a real id, an email address, a card number or an
outside URL, and validates every signal a fixture records, in a `.signal.json` or a `.lookup.json`'s
`purchased`, against the schemas in `openapi.yaml`. Those name every field a signal has, so a misspelled or
extra field fails too. This repo's CI runs it on every pull request, and `node run.mjs all test` runs it.

## The .NET copy

`paysignal-dotnet`'s tests read a frozen copy of this folder, in its `test/fixtures`, so its CI needs no access
to this repo. After changing a fixture here, commit it, then run `node run.mjs dotnet fixtures` and commit the
copy there. The copy carries a stamp, `frozen-copy.json`, with this repo's commit it came from and a hash of its
content: `paysignal-dotnet`'s CI fails when the copy doesn't match the hash, as after an edit made there by hand,
or when the commit is marked `-dirty`, as when the fixtures were copied before they were committed here.
`node run.mjs dotnet copies`, part of `node run.mjs all test`, fails while the copy differs from this folder.
