using System.Collections.Concurrent;

namespace Rask.Core.Querying;

/// <summary>When each table was last saved to, by this process, on the clock of <see cref="QueryChanges.Next" />: what was read of it before that is old.</summary>
/// <remarks>For rows nobody looks at until they are asked for, a picker's: a query on screen is told of the save, and these need no telling, only the question.</remarks>
internal static class LastSaves
{
    private static readonly ConcurrentDictionary<Type, long> Last = [];

    /// <summary>Whether anything is asked of at all: a save looks through what it wrote only for somebody.</summary>
    internal static bool IsOn => !Last.IsEmpty;

    /// <summary>Whether saves of <paramref name="table" /> are noted.</summary>
    internal static bool IsKept(Type table) => Last.ContainsKey(table);

    /// <summary>From here on saves of <paramref name="tables" /> are noted: called before they are read. For as long as the process runs, a few types in all.</summary>
    internal static void Keep(IReadOnlyList<Type> tables)
    {
        foreach (var table in tables)
        {
            Last.TryAdd(table, 0);
        }
    }

    internal static void Note(IReadOnlyCollection<Type> types, long change)
    {
        foreach (var type in types.Where(IsKept))
        {
            Last.AddOrUpdate(type, static (_, now) => now, static (_, before, now) => Math.Max(before, now), change);
        }
    }

    /// <summary>Whether any of <paramref name="tables" /> was saved to after the change <paramref name="since" />.</summary>
    internal static bool Any(IReadOnlyList<Type> tables, long since) => tables.Any(table => Last.TryGetValue(table, out var at) && at > since);
}
