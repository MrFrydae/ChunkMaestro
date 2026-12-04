using ChunkMaestro.Domain;
using System.Globalization;

namespace ChunkMaestro.Presentation;

/// <summary>
/// Display formatting for local metadata identities. Labels distinguish same-named fleets for people;
/// they are never identity, join or selection keys. Typed IDs remain authoritative.
/// IDs are assigned at local registration and do not prove agent enrollment or host identity.
/// </summary>
public static class InventoryIdentity
{
    /// <summary>Canonical lowercase hyphenated (D-format) text for a fleet ID.</summary>
    public static string Format(FleetId id)
    {
        return Format(id.Value);
    }

    /// <summary>Canonical lowercase hyphenated (D-format) text for a host ID.</summary>
    public static string Format(HostId id)
    {
        return Format(id.Value);
    }

    /// <summary>Canonical lowercase hyphenated (D-format) text for an instance ID.</summary>
    public static string Format(InstanceId id)
    {
        return Format(id.Value);
    }

    /// <summary>
    /// Whether another fleet in <paramref name="fleets"/> has the same name, ignoring case.
    /// Callers pass the complete snapshot, not a search-filtered subset.
    /// </summary>
    public static bool SharesName(Fleet fleet, IEnumerable<Fleet>? fleets)
    {
        return fleets?.Any(other => other.Id != fleet.Id &&
            string.Equals(other.Name, fleet.Name, StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>Raw fleet name, with its canonical ID appended only when another fleet shares that name.</summary>
    public static string FleetLabel(string name, FleetId id, bool sharedName)
    {
        return sharedName ? $"{name} · Fleet ID: {Format(id)}" : name;
    }

    /// <summary>Display label for <paramref name="fleet"/> within the complete set of <paramref name="fleets"/>.</summary>
    public static string FleetLabel(Fleet fleet, IEnumerable<Fleet>? fleets)
    {
        return FleetLabel(fleet.Name, fleet.Id, SharesName(fleet, fleets));
    }

    /// <summary>IDs of fleets whose names occur more than once in the complete snapshot, ignoring case.</summary>
    internal static HashSet<FleetId> SharedFleetNames(IEnumerable<Fleet> fleets)
    {
        HashSet<FleetId> shared = [];
        foreach (IGrouping<string, Fleet> group in fleets.GroupBy(fleet => fleet.Name, StringComparer.OrdinalIgnoreCase))
        {
            Fleet[] members = group.ToArray();
            if (members.Length > 1)
            {
                shared.UnionWith(members.Select(fleet => fleet.Id));
            }
        }

        return shared;
    }

    private static string Format(Guid value)
    {
        return value.ToString("D", CultureInfo.InvariantCulture);
    }
}
