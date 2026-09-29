namespace PaySignal.Setup;

/// <summary>How a setup finding came out.</summary>
public enum SetupStatus
{
    /// <summary>As it should be.</summary>
    Ok,

    /// <summary>Worth knowing, nothing to fix.</summary>
    Info,

    /// <summary>Works, but probably not as intended.</summary>
    Warning,

    /// <summary>Deliveries fail or never arrive until it is fixed, or it could not be checked.</summary>
    Problem,
}
