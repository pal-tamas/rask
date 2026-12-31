using System.Collections.Concurrent;

namespace Rask;

/// <summary>shadcn's <c>cn</c>: classes joined, and of two that say the same thing the last one stays.</summary>
public static partial class Tailwind
{
    // What a page says again and again: a part's own classes, mostly with nothing beside them.
    private const int KeptAtMost = 2000;
    private static readonly ConcurrentDictionary<string, string> Kept = new(StringComparer.Ordinal);

    /// <summary><paramref name="classes" /> as one, the later over the earlier: <c>Cn("px-2 text-sm", Class)</c>.</summary>
    public static string Cn(string classes, string? more = null) => Merged(more is null ? classes : classes + " " + more);

    /// <summary>Several, those that are there.</summary>
    public static string Cn(params ReadOnlySpan<string?> classes)
    {
        var all = new StringBuilder();
        foreach (var one in classes)
        {
            if (!string.IsNullOrEmpty(one))
            {
                all.Append(all.Length == 0 ? "" : " ").Append(one);
            }
        }

        return Merged(all.ToString());
    }

    private static string Merged(string classes)
    {
        if (Kept.TryGetValue(classes, out var kept))
        {
            return kept;
        }

        if (Kept.Count >= KeptAtMost)
        {
            Kept.Clear();
        }

        return Kept[classes] = Merge(classes);
    }
}
