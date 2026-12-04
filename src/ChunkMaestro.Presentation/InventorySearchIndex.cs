using ChunkMaestro.Domain;
using System.Globalization;

namespace ChunkMaestro.Presentation;

internal sealed class InventorySearchIndex
{
    private const string UnknownTargetStatus = "Not enrolled / unknown";

    /// <summary>
    /// Shortest term matched against canonical IDs: eight characters, such as the leading GUID group.
    /// Shorter name or port fragments could otherwise introduce unrelated matches from ID digits.
    /// </summary>
    internal const int MinimumIdTermLength = 8;

    private readonly List<Entry> fleets = [];

    public InventorySearchIndex(FleetInventory snapshot)
    {
        ILookup<FleetId, Host> hosts = snapshot.Hosts.ToLookup(host => host.FleetId);
        ILookup<HostId, Instance> instances = snapshot.Instances.ToLookup(instance => instance.HostId);
        // Duplicate-name labels come from the complete snapshot, never a search-filtered subset.
        HashSet<FleetId> sharedFleetNames = InventoryIdentity.SharedFleetNames(snapshot.Fleets);
        foreach (Fleet fleet in snapshot.Fleets)
        {
            Host[] fleetHosts = hosts[fleet.Id].ToArray();
            int fleetInstances = fleetHosts.Sum(host => instances[host.Id].Count());
            bool sharedName = sharedFleetNames.Contains(fleet.Id);
            string fleetId = InventoryIdentity.Format(fleet.Id);
            InventoryParentEntry fleetParent = new(InventoryTargetKind.Fleet, fleet.Id, null, fleet.Name, fleet.Name,
                null, fleetHosts.Length, fleetInstances, null, snapshot.RetrievedAt, sharedName);
            string fleetLine = $"Fleet · {fleetParent.FleetLabel}";
            string fleetCounts = $"{fleetParent.HostCountText} · {fleetParent.InstanceCountText}";
            InventoryTreeRow fleetRow = new(InventoryTargetKind.Fleet, 0, fleet.Name,
                sharedName ? $"Fleet ID: {fleetId} · {fleetCounts}" : fleetCounts, [], "Local grouping",
                $"{fleetLine} · {fleetCounts}", fleetParent, null);
            // Search text is one target's own metadata plus its ancestor path; IDs follow the same path.
            Entry fleetEntry = new(fleet.Name, fleetId, [fleetLine], fleetRow);
            fleets.Add(fleetEntry);
            foreach (Host host in fleetHosts)
            {
                Instance[] hostInstances = instances[host.Id].ToArray();
                string hostPath = $"{fleet.Name} {host.Name} {host.Address}";
                string hostIds = $"{fleetId} {InventoryIdentity.Format(host.Id)}";
                string hostLine = $"Host · {host.Name} · {host.Address} · {UnknownTargetStatus} · Last contact: unavailable";
                InventoryParentEntry hostParent = new(InventoryTargetKind.Host, fleet.Id, host.Id, host.Name, fleet.Name,
                    host.Address, 1, hostInstances.Length, host.RegisteredAt, snapshot.RetrievedAt, sharedName);
                InventoryTreeRow hostRow = new(InventoryTargetKind.Host, 1, host.Name,
                    $"{host.Address} · {hostParent.InstanceCountText}", [], UnknownTargetStatus,
                    $"{hostLine} · Fleet: {hostParent.FleetLabel} · {hostParent.InstanceCountText}", hostParent, null);
                Entry hostEntry = new(hostPath, hostIds, [$"  {hostLine}"], hostRow);
                fleetEntry.Children.Add(hostEntry);
                foreach (Instance instance in hostInstances)
                {
                    hostEntry.Children.Add(CreateInstanceEntry(snapshot, fleet, host, hostPath, hostIds, instance, sharedName));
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

    private static Entry CreateInstanceEntry(FleetInventory snapshot, Fleet fleet, Host host, string hostPath, string hostIds,
        Instance instance, bool sharedFleetName)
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
            snapshot.RetrievedAt, endpointDetails.ToArray(), endpointSummaries.ToArray(), sharedFleetName);
        string accessible = string.Join(" · ", [
            $"Instance · {instance.Name}",
            $"Fleet: {inspector.FleetLabel}",
            $"Host: {host.Name}",
            host.Address,
            $"Service: {instance.ServiceName}",
            UnknownTargetStatus,
            .. endpointDetails
        ]);
        InventoryTreeRow row = new(InventoryTargetKind.Instance, 2, instance.Name, instance.ServiceName,
            endpointSummaries.ToArray(), UnknownTargetStatus, accessible, null, inspector);
        return new Entry(string.Join(' ', fields), $"{hostIds} {InventoryIdentity.Format(instance.Id)}", lines, row);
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

        if (count == 0 && !terms.All(entry.Matches))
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

    /// <param name="SearchText">This target's metadata and its ancestors' metadata.</param>
    /// <param name="IdText">Canonical IDs of this target and its ancestors, never siblings or descendants.</param>
    private sealed record Entry(string SearchText, string IdText, IReadOnlyList<string> Rows, InventoryTreeRow Row)
    {
        /// <summary>Literal case-insensitive containment in this one target's path.</summary>
        public bool Matches(string term)
        {
            return SearchText.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (term.Length >= MinimumIdTermLength && IdText.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        public List<Entry> Children
        {
            get;
        } = [];
    }
}

internal sealed record InventorySearchResult(IReadOnlyList<string> Rows, int ItemCount,
    IReadOnlyList<InstanceInspectorEntry> Instances, IReadOnlyList<InventoryTreeRow> Tree);
