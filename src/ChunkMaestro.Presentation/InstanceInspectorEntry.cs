using ChunkMaestro.Domain;

namespace ChunkMaestro.Presentation;

/// <summary>
/// Read-only registered metadata from one local snapshot; conveys no host capability.
/// <paramref name="HasSharedFleetName"/> is computed from the complete snapshot and only affects labels.
/// </summary>
public sealed record InstanceInspectorEntry(InstanceId Id, HostId HostId, FleetId FleetId,
    string InstanceName, string FleetName, string HostName, string HostAddress, string ServiceName,
    DateTimeOffset RegisteredAt, DateTimeOffset SnapshotReadAt, IReadOnlyList<string> Endpoints,
    IReadOnlyList<string> EndpointSummaries, bool HasSharedFleetName)
{
    /// <summary>Raw parent fleet name, plus its Fleet ID only when another fleet has the same name.</summary>
    public string FleetLabel => InventoryIdentity.FleetLabel(FleetName, FleetId, HasSharedFleetName);

    /// <summary>Canonical instance ID (local metadata, not proof of enrollment).</summary>
    public string InstanceIdText => InventoryIdentity.Format(Id);

    /// <summary>Canonical parent host ID.</summary>
    public string HostIdText => InventoryIdentity.Format(HostId);

    /// <summary>Canonical ancestor fleet ID.</summary>
    public string FleetIdText => InventoryIdentity.Format(FleetId);

    /// <summary>Full target context used as the accessible row name; duplicate names stay distinguishable.</summary>
    public string DisplayName => $"{InstanceName} · Fleet: {FleetLabel} · Host: {HostName} · {HostAddress} · Service: {ServiceName}";

    /// <summary>Parent context shown beneath the instance name in table rows.</summary>
    public string ContextLabel => $"{HostName} · {HostAddress} · {FleetLabel}";

    /// <summary>Compact edition/transport/port lines; Java TCP and Bedrock UDP stay separate.</summary>
    public string EndpointSummaryText => string.Join(Environment.NewLine, EndpointSummaries);

    /// <summary>Registration time with an explicit offset, formatted independently of the user's culture.</summary>
    public string RegisteredAtText => InventoryTime.Format(RegisteredAt);

    /// <summary>Local cache read time. This is never a host contact time.</summary>
    public string SnapshotReadAtText => $"{InventoryTime.Format(SnapshotReadAt)} · NOT a host contact";
}
