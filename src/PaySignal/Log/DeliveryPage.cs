namespace PaySignal.Log;

/// <summary>One page of the delivery log, newest first.</summary>
/// <param name="Entries">The entries on this page.</param>
/// <param name="NextCursor">
/// Where the next, older page starts: passed back as the cursor to get it. Opaque to the caller. Null when
/// this is the last page.
/// </param>
public sealed record DeliveryPage(IReadOnlyList<WebhookLogEntry> Entries, string? NextCursor);
