using ChunkMaestro.Domain;

namespace ChunkMaestro.Presentation;

/// <summary>Kind of registered inventory target shown in the hierarchy.</summary>
public enum InventoryTargetKind
{
    /// <summary>Local grouping of hosts.</summary>
    Fleet,
    /// <summary>Manually registered host metadata.</summary>
    Host,
    /// <summary>Manually registered Minecraft service metadata.</summary>
    Instance
}

/// <summary>
/// Read-only fleet or host metadata from one local snapshot, including parents without children.
/// Conveys no enrollment, reachability or operation capability.
/// </summary>
public sealed record InventoryParentEntry(InventoryTargetKind Kind, FleetId FleetId, HostId? HostId,
    string Name, string FleetName, string? HostAddress, int HostCount, int InstanceCount,
    DateTimeOffset? RegisteredAt, DateTimeOffset SnapshotReadAt)
{
    public bool IsHost => Kind == InventoryTargetKind.Host;

    public bool IsFleet => Kind == InventoryTargetKind.Fleet;

    public string KindLabel => IsHost ? "Host" : "Fleet";

    public string ContextLabel => IsHost ? $"{HostAddress} · {FleetName}" : "Local fleet grouping";

    public string HostCountText => HostCount switch
    {
        0 => "No hosts registered",
        1 => "1 registered host",
        _ => $"{HostCount} registered hosts"
    };

    public string InstanceCountText => InstanceCount switch
    {
        0 => "No instances registered",
        1 => "1 registered instance",
        _ => $"{InstanceCount} registered instances"
    };

    public string RegisteredAtText => RegisteredAt is DateTimeOffset registered
        ? InventoryTime.Format(registered)
        : "Not recorded for fleets";

    public string SnapshotReadAtText => $"{InventoryTime.Format(SnapshotReadAt)} · NOT a host contact";

    /// <summary>Full context used as the accessible name; duplicate host names remain distinguishable.</summary>
    public string DisplayName => IsHost
        ? $"Host {Name} · {HostAddress} · Fleet: {FleetName} · {InstanceCountText}"
        : $"Fleet {Name} · {HostCountText} · {InstanceCountText}";

    /// <summary>Stable identity comparison; names and counts are not identity.</summary>
    public bool IsSameTarget(InventoryParentEntry? other)
    {
        return other is not null && other.Kind == Kind && other.FleetId == FleetId && other.HostId == HostId;
    }
}
