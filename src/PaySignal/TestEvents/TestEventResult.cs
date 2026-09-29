namespace PaySignal.TestEvents;

/// <summary>What came of asking a provider to send a test event.</summary>
/// <param name="Ok">
/// True once the provider accepted the request and ran it — even when the delivery itself then failed or
/// was refused, which is exactly what a test event can be for. False for a setup problem that stopped it
/// before anything was sent: no key, no matching destination, the provider unreachable.
/// </param>
/// <param name="Detail">Words for a person: what happened, or why it could not be sent.</param>
/// <param name="EventId">
/// The provider's id for the simulated event, when one was sent. Lets the page jump straight to it on
/// Deliveries.
/// </param>
/// <param name="DeliveryStatus">
/// How the provider says the delivery went, in its own words (such as <c>success</c> or <c>failed</c>), or
/// <c>timed-out</c> when it had not reported a result by the time PaySignal stopped waiting. Null when
/// <see cref="Ok"/> is false.
/// </param>
public sealed record TestEventResult(bool Ok, string Detail, string? EventId, string? DeliveryStatus);
