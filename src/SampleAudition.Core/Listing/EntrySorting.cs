using SampleAudition.Core.Browsing;
using SampleAudition.Core.Metadata;

namespace SampleAudition.Core.Listing;

public enum SortColumn
{
    Name,
    Duration,
    SampleRate,
    BitDepth,
    Channels,
    Bpm,
    Key,
    Size,
}

/// <summary>What the sorter needs to know about a row in the sample list.</summary>
public interface ISortableEntry
{
    bool IsFolder { get; }
    string Name { get; }
    long? SizeBytes { get; }
    SampleMetadata? Metadata { get; }
}

/// <summary>
/// Sorts folders first (always by name), then samples by the chosen column.
/// Missing values (metadata not loaded yet, or absent) go last regardless of direction; ties fall back to name.
/// </summary>
public sealed class EntryComparer(SortColumn column, bool descending) : IComparer<ISortableEntry>
{
    public SortColumn Column { get; } = column;
    public bool Descending { get; } = descending;

    public int Compare(ISortableEntry? x, ISortableEntry? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        if (x.IsFolder != y.IsFolder) return x.IsFolder ? -1 : 1;
        if (x.IsFolder) return NameOrder(x, y);

        int result = Column switch
        {
            SortColumn.Duration => CompareValues(x.Metadata?.Duration, y.Metadata?.Duration),
            SortColumn.SampleRate => CompareValues(x.Metadata?.SampleRate, y.Metadata?.SampleRate),
            SortColumn.BitDepth => CompareValues(x.Metadata?.BitDepth, y.Metadata?.BitDepth),
            SortColumn.Channels => CompareValues(x.Metadata?.Channels, y.Metadata?.Channels),
            SortColumn.Bpm => CompareValues(x.Metadata?.Bpm, y.Metadata?.Bpm),
            SortColumn.Key => CompareKeys(x.Metadata?.Key, y.Metadata?.Key),
            SortColumn.Size => CompareValues(x.SizeBytes, y.SizeBytes),
            _ => ApplyDirection(NameOrder(x, y)),
        };

        return result != 0 ? result : NameOrder(x, y);
    }

    private int CompareValues<T>(T? a, T? b) where T : struct, IComparable<T>
    {
        if (a is null || b is null) return MissingLast(a.HasValue, b.HasValue);
        return ApplyDirection(a.Value.CompareTo(b.Value));
    }

    private int CompareKeys(string? a, string? b)
    {
        if (a is null || b is null) return MissingLast(a is not null, b is not null);
        return ApplyDirection(NaturalStringComparer.Instance.Compare(a, b));
    }

    private static int MissingLast(bool aHas, bool bHas) => aHas == bHas ? 0 : aHas ? -1 : 1;

    private int ApplyDirection(int result) => Descending ? -result : result;

    private static int NameOrder(ISortableEntry x, ISortableEntry y) =>
        NaturalStringComparer.Instance.Compare(x.Name, y.Name);
}

public static class NameFilter
{
    /// <summary>Case-insensitive substring match. An empty filter matches everything.</summary>
    public static bool Matches(string name, string? filter) =>
        string.IsNullOrWhiteSpace(filter) || name.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase);
}
