using System.Collections.Concurrent;
using System.Reflection;

namespace Rask.Data;

/// <summary>
///     Refuses a generic write on an aggregate whose assembly is given read faces only (<see cref="ReadFacesOnlyAttribute" />):
///     such a package maps its tables by hand, and a <c>Save()</c> through the app's model would write a table nobody
///     generated writes for.
/// </summary>
/// <remarks>
///     Asked of the aggregate's RUNTIME type, whose assembly is the one that declared it — not a base class's, which may
///     be a package's that is read faces only.
/// </remarks>
internal static class ReadFacesOnlyWrites
{
    private static readonly ConcurrentDictionary<Assembly, bool> Marked = new();

    /// <summary>Throws when <paramref name="aggregate" />'s assembly is read faces only.</summary>
    /// <param name="aggregate">The aggregate written.</param>
    /// <param name="write">The write refused, as the caller wrote it: <c>Save()</c>.</param>
    /// <exception cref="InvalidOperationException">The aggregate's assembly is read faces only.</exception>
    public static void Refuse(object aggregate, string write)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        var type = aggregate.GetType();
        if (Marked.GetOrAdd(type.Assembly, static assembly => assembly.IsDefined(typeof(ReadFacesOnlyAttribute))))
        {
            throw new InvalidOperationException(
                $"{type.Name}.{write} is refused: {type.Assembly.GetName().Name} maps its own tables and is given read "
                + "faces only (RaskReadFacesOnly), so its aggregates have no generated writes. Write it through that "
                + "package's own API.");
        }
    }
}
