using ChunkMaestro.Domain;

namespace ChunkMaestro.Presentation;

/// <summary>Read-only registered metadata from one local snapshot; conveys no host capability.</summary>
public sealed record InstanceInspectorEntry(InstanceId Id, HostId HostId, FleetId FleetId,
    string InstanceName, string FleetName, string HostName, string HostAddress, string ServiceName,
    DateTimeOffset RegisteredAt, DateTimeOffset SnapshotReadAt, IReadOnlyList<string> Endpoints,
    IReadOnlyList<string> EndpointSummaries)
{
    /// <summary>Full target context used as the accessible row name; duplicate names stay distinguishable.</summary>
    public string DisplayName => $"{InstanceName} · Fleet: {FleetName} · Host: {HostName} · {HostAddress} · Service: {ServiceName}";

    /// <summary>Parent context shown beneath the instance name in table rows.</summary>
    public string ContextLabel => $"{HostName} · {HostAddress} · {FleetName}";

    /// <summary>Compact edition/transport/port lines; Java TCP and Bedrock UDP stay separate.</summary>
    public string EndpointSummaryText => string.Join(Environment.NewLine, EndpointSummaries);

    /// <summary>Registration time with an explicit offset, formatted independently of the user's culture.</summary>
    public string RegisteredAtText => InventoryTime.Format(RegisteredAt);

    /// <summary>Local cache read time. This is never a host contact time.</summary>
    public string SnapshotReadAtText => $"{InventoryTime.Format(SnapshotReadAt)} · NOT a host contact";
}
