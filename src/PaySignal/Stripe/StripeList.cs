using System.Text.Json;

namespace PaySignal.Stripe;

/// <summary>What a Stripe list call read.</summary>
/// <param name="Items">The objects, in the order Stripe listed them, newest first.</param>
/// <param name="Truncated">
/// True when Stripe still had more at the page cap, so the list is incomplete: something missing from it may simply
/// not have been read.
/// </param>
internal sealed record StripeList(IReadOnlyList<JsonElement> Items, bool Truncated);
