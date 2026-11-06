namespace PaySignal.Setup;

/// <summary>What a setup check needs to know about this app.</summary>
/// <param name="WebhookPath">
/// The path this app receives the provider's webhook at, such as <c>/paysignal/webhook/paddle</c>. A
/// destination is this app's when its URL's path ends in it, on a segment boundary, so a gateway may strip
/// a prefix the app never sees. The host is not compared, since behind a CDN or gateway the app may not see
/// the host the provider calls.
/// </param>
/// <param name="RequestHost">
/// The host the admin page was opened at, to point out the destination on the same host when there are
/// several (one per environment, in one account). Only a hint.
/// </param>
public sealed record SetupCheckContext(string WebhookPath, string? RequestHost);
