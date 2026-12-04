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
/// Conveys no enrollment, reachability or operation capability. <paramref name="HasSharedFleetName"/>
/// is computed from the complete snapshot and only affects labels, never identity.
/// </summary>
public sealed record InventoryParentEntry(InventoryTargetKind Kind, FleetId FleetId, HostId? HostId,
    string Name, string FleetName, string? HostAddress, int HostCount, int InstanceCount,
    DateTimeOffset? RegisteredAt, DateTimeOffset SnapshotReadAt, bool HasSharedFleetName)
{
    public bool IsHost => Kind == InventoryTargetKind.Host;

    public bool IsFleet => Kind == InventoryTargetKind.Fleet;

    public string KindLabel => IsHost ? "Host" : "Fleet";

    /// <summary>Raw fleet name, plus its Fleet ID only when another fleet has the same name.</summary>
    public string FleetLabel => InventoryIdentity.FleetLabel(FleetName, FleetId, HasSharedFleetName);

    /// <summary>Canonical fleet ID: the inspected fleet itself, or the host's parent fleet.</summary>
    public string FleetIdText => InventoryIdentity.Format(FleetId);

    /// <summary>Canonical host ID; empty for fleets, which have no host identity.</summary>
    public string HostIdText => HostId is HostId host ? InventoryIdentity.Format(host) : "";

    public string ContextLabel => IsHost ? $"{HostAddress} · {FleetLabel}" :
        HasSharedFleetName ? $"Local fleet grouping · Fleet ID: {FleetIdText}" :
        "Local fleet grouping";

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
        ? $"Host {Name} · {HostAddress} · Fleet: {FleetLabel} · {InstanceCountText}"
        : $"Fleet {FleetLabel} · {HostCountText} · {InstanceCountText}";

    /// <summary>
    /// Stable typed identity comparison: a fleet by its fleet ID, a host by its host ID. A host moved to
    /// another fleet is the same target. Names, labels, counts and equal GUID values of another kind are not identity.
    /// </summary>
    public bool IsSameTarget(InventoryParentEntry? other)
    {
        if (other is null || other.Kind != Kind)
        {
            return false;
        }

        return IsHost ? other.HostId == HostId : other.FleetId == FleetId;
    }
}
