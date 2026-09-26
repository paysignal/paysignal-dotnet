namespace PaySignal;

/// <summary>How many handlers ran for a signal, and how many of them failed.</summary>
/// <param name="Handled">Handlers that finished without throwing.</param>
/// <param name="Failed">Handlers that threw. Any failure makes the webhook ask the provider to redeliver.</param>
public sealed record DispatchOutcome(int Handled, int Failed)
{
    /// <summary>True when no handler failed, including when there were none.</summary>
    public bool Succeeded => Failed == 0;
}
