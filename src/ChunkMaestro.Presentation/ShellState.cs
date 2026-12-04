namespace ChunkMaestro.Presentation;

/// <summary>Implemented desktop destinations. Future destinations are deliberately absent.</summary>
public enum ShellSection
{
    /// <summary>Registered fleet, host and instance metadata.</summary>
    Inventory,
    /// <summary>Session storage attestation, open, reload and lifecycle state.</summary>
    LocalStorage
}

/// <summary>Representation of the registered inventory list.</summary>
public enum InventoryView
{
    /// <summary>Instance-centered table with parent context.</summary>
    Instances,
    /// <summary>Fleet, host and instance hierarchy including empty parents.</summary>
    Hierarchy
}

/// <summary>Local metadata registration surface currently shown, if any.</summary>
public enum RegistrationKind
{
    /// <summary>No registration surface is open.</summary>
    None,
    /// <summary>Register a fleet.</summary>
    Fleet,
    /// <summary>Register a host beneath a selected fleet.</summary>
    Host,
    /// <summary>Register an instance beneath a selected host.</summary>
    Instance
}
