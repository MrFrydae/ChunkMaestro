using System.Globalization;

namespace ChunkMaestro.Presentation;

/// <summary>Unambiguous display of stored instants. Keeps the recorded offset; no timezone policy is applied.</summary>
internal static class InventoryTime
{
    public static string Format(DateTimeOffset value)
    {
        return value.ToString("yyyy'-'MM'-'dd' 'HH':'mm':'ss' UTC'zzz", CultureInfo.InvariantCulture);
    }
}
