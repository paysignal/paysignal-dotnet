namespace PaySignal;

/// <summary>
/// A call to a payment provider could not be made: the provider is not configured, refused the
/// request, or answered with something PaySignal cannot use.
/// </summary>
public sealed class PaySignalException : Exception
{
    /// <summary>Creates the exception with a message saying what failed.</summary>
    public PaySignalException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the failure that caused it.</summary>
    public PaySignalException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
