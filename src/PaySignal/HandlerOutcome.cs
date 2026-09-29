namespace PaySignal;

/// <summary>How one handler went for one delivery, as the delivery log keeps it.</summary>
/// <param name="Handler">The handler's class name, without its namespace.</param>
/// <param name="Succeeded">False when it threw.</param>
/// <param name="Error">
/// The type of the exception it threw, such as <c>TimeoutException</c>. Never the message, which can carry
/// anything the app put in it, a buyer's email included; the app's own log has the whole exception.
/// </param>
public sealed record HandlerOutcome(string Handler, bool Succeeded, string? Error = null);
