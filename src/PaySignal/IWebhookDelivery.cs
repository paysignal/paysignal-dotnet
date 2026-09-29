namespace PaySignal;

/// <summary>
/// The webhook delivery a handler is running for. A handler asks for it to point the delivery log at the
/// record it touched, so the admin area can list every delivery for that record. A handler that does not
/// care never asks for it, and when the app keeps no log, linking does nothing.
/// </summary>
public interface IWebhookDelivery
{
    /// <summary>
    /// Records that this delivery touched one of the app's own records, as in
    /// <c>delivery.Link("license", "L-ABC123")</c>. PaySignal interprets neither part: the type groups the
    /// links, so the log can list every licence-linked delivery, and <c>AdminOptions.LinkTo</c> can give the
    /// type a page in the app to open. Linking the same record twice keeps one link.
    /// </summary>
    /// <param name="type">A short lowercase token: a letter, then letters, digits, <c>-</c> or <c>_</c>; 32 characters at most.</param>
    /// <param name="id">The record's id in the app; 128 characters at most.</param>
    /// <exception cref="ArgumentException">
    /// The type is not such a token, or the id is empty, too long, or holds a control character.
    /// </exception>
    void Link(string type, string id);
}
