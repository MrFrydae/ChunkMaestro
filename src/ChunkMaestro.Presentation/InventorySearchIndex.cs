using ChunkMaestro.Domain;
using System.Globalization;

namespace ChunkMaestro.Presentation;

internal sealed class InventorySearchIndex
{
    private const string UnknownTargetStatus = "Not enrolled / unknown";
    private readonly List<Entry> fleets = [];

    public InventorySearchIndex(FleetInventory snapshot)
    {
        ILookup<FleetId, Host> hosts = snapshot.Hosts.ToLookup(host => host.FleetId);
        ILookup<HostId, Instance> instances = snapshot.Instances.ToLookup(instance => instance.HostId);
        foreach (Fleet fleet in snapshot.Fleets)
        {
            Host[] fleetHosts = hosts[fleet.Id].ToArray();
            int fleetInstances = fleetHosts.Sum(host => instances[host.Id].Count());
            string fleetLine = $"Fleet · {fleet.Name}";
            InventoryParentEntry fleetParent = new(InventoryTargetKind.Fleet, fleet.Id, null, fleet.Name, fleet.Name,
                null, fleetHosts.Length, fleetInstances, null, snapshot.RetrievedAt);
            InventoryTreeRow fleetRow = new(InventoryTargetKind.Fleet, 0, fleet.Name,
                $"{fleetParent.HostCountText} · {fleetParent.InstanceCountText}", [], "Local grouping",
                $"{fleetLine} · {fleetParent.HostCountText} · {fleetParent.InstanceCountText}", fleetParent, null);
            Entry fleetEntry = new(fleet.Name, [fleetLine], fleetRow);
            fleets.Add(fleetEntry);
            foreach (Host host in fleetHosts)
            {
                Instance[] hostInstances = instances[host.Id].ToArray();
                string hostPath = $"{fleet.Name} {host.Name} {host.Address}";
                string hostLine = $"Host · {host.Name} · {host.Address} · {UnknownTargetStatus} · Last contact: unavailable";
                InventoryParentEntry hostParent = new(InventoryTargetKind.Host, fleet.Id, host.Id, host.Name, fleet.Name,
                    host.Address, 1, hostInstances.Length, host.RegisteredAt, snapshot.RetrievedAt);
                InventoryTreeRow hostRow = new(InventoryTargetKind.Host, 1, host.Name,
                    $"{host.Address} · {hostParent.InstanceCountText}", [], UnknownTargetStatus,
                    $"{hostLine} · Fleet: {fleet.Name} · {hostParent.InstanceCountText}", hostParent, null);
                Entry hostEntry = new(hostPath, [$"  {hostLine}"], hostRow);
                fleetEntry.Children.Add(hostEntry);
                foreach (Instance instance in hostInstances)
                {
                    hostEntry.Children.Add(CreateInstanceEntry(snapshot, fleet, host, hostPath, instance));
                }
            }
        }
    }

    public InventorySearchResult Filter(string query)
    {
        string[] terms = query.Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries);
        List<string> rows = [];
        List<InventoryTreeRow> tree = [];
        List<InstanceInspectorEntry> instances = [];
        int count = 0;
        foreach (Entry fleet in fleets)
        {
            count += AppendMatches(fleet, terms, rows, tree, instances);
        }

        return new InventorySearchResult(rows, count, instances, tree);
    }

    private static Entry CreateInstanceEntry(FleetInventory snapshot, Fleet fleet, Host host, string hostPath, Instance instance)
    {
        string instanceLine = $"Instance · {instance.Name} · {instance.ServiceName} · {UnknownTargetStatus}";
        List<string> lines = [$"    {instanceLine}"];
        List<string> fields = [hostPath, instance.Name, instance.ServiceName];
        List<string> endpointDetails = [];
        List<string> endpointSummaries = [];
        foreach (Endpoint endpoint in instance.Endpoints)
        {
            string transport = endpoint.Transport.ToString().ToUpperInvariant();
            string port = endpoint.Port.ToString(CultureInfo.InvariantCulture);
            string detail = $"{endpoint.Edition} {transport} · {endpoint.Address}:{port} · Health: unknown (not probed)";
            endpointDetails.Add(detail);
            endpointSummaries.Add(string.Equals(endpoint.Address, host.Address, StringComparison.Ordinal)
                ? $"{endpoint.Edition} {transport} {port}"
                : $"{endpoint.Edition} {transport} {endpoint.Address}:{port}");
            lines.Add($"      {detail}");
            fields.Add($"{endpoint.Edition} {transport} {endpoint.Address} {port}");
        }

        InstanceInspectorEntry inspector = new(instance.Id, host.Id, fleet.Id, instance.Name,
            fleet.Name, host.Name, host.Address, instance.ServiceName, instance.RegisteredAt,
            snapshot.RetrievedAt, endpointDetails.ToArray(), endpointSummaries.ToArray());
        string accessible = string.Join(" · ", [
            $"Instance · {instance.Name}",
            $"Fleet: {fleet.Name}",
            $"Host: {host.Name}",
            host.Address,
            $"Service: {instance.ServiceName}",
            UnknownTargetStatus,
            .. endpointDetails
        ]);
        InventoryTreeRow row = new(InventoryTargetKind.Instance, 2, instance.Name, instance.ServiceName,
            endpointSummaries.ToArray(), UnknownTargetStatus, accessible, null, inspector);
        return new Entry(string.Join(' ', fields), lines, row);
    }

    private static int AppendMatches(Entry entry, string[] terms, List<string> rows, List<InventoryTreeRow> tree,
        List<InstanceInspectorEntry> instances)
    {
        List<string> childRows = [];
        List<InventoryTreeRow> childTree = [];
        int count = 0;
        foreach (Entry child in entry.Children)
        {
            count += AppendMatches(child, terms, childRows, childTree, instances);
        }

        if (count == 0 && !terms.All(term => entry.SearchText.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            return 0;
        }

        if (entry.Row.Instance is not null)
        {
            instances.Add(entry.Row.Instance);
        }

        rows.AddRange(entry.Rows);
        rows.AddRange(childRows);
        tree.Add(entry.Row);
        tree.AddRange(childTree);
        return count + 1;
    }

    private sealed record Entry(string SearchText, IReadOnlyList<string> Rows, InventoryTreeRow Row)
    {
        public List<Entry> Children
        {
            get;
        } = [];
    }
}

internal sealed record InventorySearchResult(IReadOnlyList<string> Rows, int ItemCount,
    IReadOnlyList<InstanceInspectorEntry> Instances, IReadOnlyList<InventoryTreeRow> Tree);
