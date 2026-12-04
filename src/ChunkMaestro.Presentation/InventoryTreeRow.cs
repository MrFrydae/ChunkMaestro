namespace ChunkMaestro.Presentation;

/// <summary>
/// One structured hierarchy row from the local snapshot. Exactly one of <see cref="Parent"/> or
/// <see cref="Instance"/> is set. Its accessible text mirrors the plain-text inventory rows.
/// </summary>
public sealed record InventoryTreeRow(InventoryTargetKind Kind, int Depth, string Title, string Context,
    IReadOnlyList<string> Details, string Status, string AccessibleText,
    InventoryParentEntry? Parent, InstanceInspectorEntry? Instance)
{
    public string KindLabel => Kind switch
    {
        InventoryTargetKind.Fleet => "Fleet",
        InventoryTargetKind.Host => "Host",
        _ => "Instance"
    };

    /// <summary>Indentation in device-independent pixels; hierarchy is also conveyed by the kind label.</summary>
    public double IndentWidth => Depth * 20;

    public bool HasDetails => Details.Count > 0;

    public string DetailsText => string.Join(Environment.NewLine, Details);

    public bool IsFleet => Kind == InventoryTargetKind.Fleet;

    public bool IsHost => Kind == InventoryTargetKind.Host;

    public bool IsInstance => Kind == InventoryTargetKind.Instance;

    public bool IsSameTarget(InventoryTreeRow? other)
    {
        if (other is null)
        {
            return false;
        }

        return Instance is not null
            ? other.Instance is not null && other.Instance.Id == Instance.Id
            : Parent is not null && Parent.IsSameTarget(other.Parent);
    }
}
