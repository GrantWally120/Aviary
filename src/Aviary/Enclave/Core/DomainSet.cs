// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: 2006e5ea0296a027e20ad560897387f503be6706604be6570f9af47ad7aff855
namespace WallyFireWall.Core;

public interface IDomainSet
{
    int Count { get; }
    /// <summary>Managed bytes this set holds, for the memory report.</summary>
    long ApproxBytes { get; }
    bool Contains(ReadOnlySpan<char> asciiLower);
}

/// <summary>
/// Sorted domains packed into one byte array with an offset table, searched by binary search. Chosen over a HashSet
/// and a FrozenSet because it holds ~500,000 names in a fraction of the memory while a lookup stays in microseconds
/// (numbers in docs/WALLYFIREWALL-1.md). Immutable once built, so any number of threads can read it.
/// </summary>
public sealed class SortedDomainSet : IDomainSet
{
    public static readonly SortedDomainSet Empty = new([], [0]);
    private readonly byte[] blob;
    private readonly int[] starts;
    internal SortedDomainSet(byte[] blob, int[] starts) { this.blob = blob; this.starts = starts; }
    public int Count => starts.Length - 1;
    public long ApproxBytes => blob.LongLength + starts.LongLength * 4;

    /// <summary>Entries must already be lower-case ASCII (punycode for international names). Duplicates are dropped.</summary>
    public static SortedDomainSet Build(List<string> domains)
    {
        var builder = new DomainSetBuilder();
        foreach (var d in domains) builder.Add(d);
        return builder.Build();
    }

    public bool Contains(ReadOnlySpan<char> value)
    {
        int low = 0, high = starts.Length - 2;
        while (low <= high)
        {
            var mid = (int)(((uint)low + (uint)high) >> 1);
            var entry = new ReadOnlySpan<byte>(blob, starts[mid], starts[mid + 1] - starts[mid]);
            var order = Compare(entry, value);
            if (order == 0) return true;
            if (order < 0) low = mid + 1; else high = mid - 1;
        }
        return false;
    }

    private static int Compare(ReadOnlySpan<byte> entry, ReadOnlySpan<char> value)
    {
        var shared = Math.Min(entry.Length, value.Length);
        for (var i = 0; i < shared; i++)
        {
            if (entry[i] != value[i]) return entry[i] < value[i] ? -1 : 1;
        }
        return entry.Length.CompareTo(value.Length);
    }
}

/// <summary>
/// Collects lower-case ASCII names straight into one byte buffer (no string per name, so loading a half-million-name list
/// does not spike memory), then sorts and packs them into a <see cref="SortedDomainSet"/>.
/// </summary>
public sealed class DomainSetBuilder
{
    private byte[] buffer = new byte[1 << 20];
    private int[] starts = new int[1 << 16];
    private int length, count;
    public int Count => count;

    public void Add(ReadOnlySpan<byte> asciiLower)
    {
        if ((long)length + asciiLower.Length > int.MaxValue / 2) throw new InvalidDataException("List is too large to hold.");
        if (length + asciiLower.Length > buffer.Length) Array.Resize(ref buffer, Math.Max(buffer.Length * 2, length + asciiLower.Length));
        if (count + 2 > starts.Length) Array.Resize(ref starts, starts.Length * 2);
        starts[count++] = length;
        asciiLower.CopyTo(buffer.AsSpan(length));
        length += asciiLower.Length;
    }

    public void Add(string asciiLower)
    {
        Span<byte> bytes = asciiLower.Length <= 512 ? stackalloc byte[asciiLower.Length] : new byte[asciiLower.Length];
        for (var i = 0; i < asciiLower.Length; i++) bytes[i] = (byte)asciiLower[i];
        Add(bytes);
    }

    public SortedDomainSet Build()
    {
        starts[count] = length;
        var data = buffer; var offsets = starts;
        var order = new int[count];
        for (var i = 0; i < order.Length; i++) order[i] = i;
        Array.Sort(order, (a, b) => data.AsSpan(offsets[a], offsets[a + 1] - offsets[a]).SequenceCompareTo(data.AsSpan(offsets[b], offsets[b + 1] - offsets[b])));
        var blob = new byte[length]; var packed = new int[count + 1];
        var kept = 0; var position = 0; var previous = -1;
        foreach (var index in order)
        {
            var entry = data.AsSpan(offsets[index], offsets[index + 1] - offsets[index]);
            if (previous >= 0 && entry.SequenceEqual(data.AsSpan(offsets[previous], offsets[previous + 1] - offsets[previous]))) continue;
            previous = index; packed[kept++] = position;
            entry.CopyTo(blob.AsSpan(position)); position += entry.Length;
        }
        packed[kept] = position;
        if (kept + 1 != packed.Length) Array.Resize(ref packed, kept + 1);
        if (position != blob.Length) Array.Resize(ref blob, position);
        return new SortedDomainSet(blob, packed);
    }
}

public static class HostMatcher
{
    /// <summary>
    /// Walks from the full host upward. An entry matches itself and its subdomains, never its parent, and a shared-hosting
    /// suffix (github.io, co.uk) is never tested, so one listed customer cannot taint the whole platform.
    /// </summary>
    public static bool Matches(IDomainSet set, string asciiHost, out string matchedEntry)
    {
        matchedEntry = "";
        var span = asciiHost.AsSpan();
        if (span.IsEmpty || span[0] == '[') return false;
        while (true)
        {
            if (!PublicSuffixes.IsPublicSuffix(span) && set.Contains(span)) { matchedEntry = span.ToString(); return true; }
            var dot = span.IndexOf('.');
            if (dot < 0) return false;
            var parent = span[(dot + 1)..];
            if (PublicSuffixes.IsPublicSuffix(parent)) return false;
            span = parent;
        }
    }
}
