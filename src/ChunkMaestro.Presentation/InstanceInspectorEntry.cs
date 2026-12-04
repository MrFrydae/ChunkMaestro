using ChunkMaestro.Domain;

namespace ChunkMaestro.Presentation;

/// <summary>Read-only registered metadata from one local snapshot; conveys no host capability.</summary>
public sealed record InstanceInspectorEntry(InstanceId Id, HostId HostId, FleetId FleetId,
    string InstanceName, string FleetName, string HostName, string HostAddress, string ServiceName,
    DateTimeOffset RegisteredAt, DateTimeOffset SnapshotReadAt, IReadOnlyList<string> Endpoints)
{
    public string DisplayName => $"{InstanceName} · Fleet: {FleetName} · Host: {HostName} · {HostAddress} · Service: {ServiceName}";
}
