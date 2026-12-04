using ChunkMaestro.Domain;
using System.Globalization;

namespace ChunkMaestro.Presentation;

internal sealed class InventorySearchIndex
{
    private readonly List<Entry> fleets = [];

    public InventorySearchIndex(FleetInventory snapshot)
    {
        ILookup<FleetId, Host> hosts = snapshot.Hosts.ToLookup(host => host.FleetId);
        ILookup<HostId, Instance> instances = snapshot.Instances.ToLookup(instance => instance.HostId);
        foreach (Fleet fleet in snapshot.Fleets)
        {
            Entry fleetEntry = new(fleet.Name, [$"Fleet · {fleet.Name}"]);
            fleets.Add(fleetEntry);
            foreach (Host host in hosts[fleet.Id])
            {
                string hostPath = $"{fleet.Name} {host.Name} {host.Address}";
                Entry hostEntry = new(hostPath,
                    [$"  Host · {host.Name} · {host.Address} · Not enrolled / unknown · Last contact: unavailable"]);
                fleetEntry.Children.Add(hostEntry);
                foreach (Instance instance in instances[host.Id])
                {
                    List<string> lines = [$"    Instance · {instance.Name} · {instance.ServiceName} · Not enrolled / unknown"];
                    List<string> fields = [hostPath, instance.Name, instance.ServiceName];
                    foreach (Endpoint endpoint in instance.Endpoints)
                    {
                        string transport = endpoint.Transport.ToString().ToUpperInvariant();
                        lines.Add($"      {endpoint.Edition} {transport} · {endpoint.Address}:{endpoint.Port} · Health: unknown (not probed)");
                        fields.Add($"{endpoint.Edition} {transport} {endpoint.Address} {endpoint.Port.ToString(CultureInfo.InvariantCulture)}");
                    }

                    hostEntry.Children.Add(new Entry(string.Join(' ', fields), lines));
                }
            }
        }
    }

    public InventorySearchResult Filter(string query)
    {
        string[] terms = query.Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries);
        List<string> rows = [];
        int count = 0;
        foreach (Entry fleet in fleets)
        {
            count += AppendMatches(fleet, terms, rows);
        }

        return new InventorySearchResult(rows, count);
    }

    private static int AppendMatches(Entry entry, string[] terms, List<string> rows)
    {
        List<string> children = [];
        int count = 0;
        foreach (Entry child in entry.Children)
        {
            count += AppendMatches(child, terms, children);
        }

        if (count == 0 && !terms.All(term => entry.SearchText.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            return 0;
        }

        rows.AddRange(entry.Rows);
        rows.AddRange(children);
        return count + 1;
    }

    private sealed record Entry(string SearchText, IReadOnlyList<string> Rows)
    {
        public List<Entry> Children
        {
            get;
        } = [];
    }
}

internal sealed record InventorySearchResult(IReadOnlyList<string> Rows, int ItemCount);
