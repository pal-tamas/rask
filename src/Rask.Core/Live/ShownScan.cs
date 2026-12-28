using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Values;

namespace Rask.Core.Live;

/// <summary>
///     Finds the version an aggregate is shown at in what a query handed its component: the aggregate itself or its read
///     face, alone, in a list, or held by a row or a page of rows — up to three members deep. A row of the app's own that
///     a query reading that one aggregate projected (<c>.Select(r =&gt; new Row(r.Id, r.Version, …))</c>) is read by its own
///     <c>Id</c> and <c>Version</c>.
/// </summary>
/// <remarks>
///     Run only when an entry asks (<see cref="ShownVersions" />), never as a page renders: a page that writes nothing pays
///     nothing for it. A type's walk is read once and kept.
/// </remarks>
internal static class ShownScan
{
    private const int Depth = 3;

    // The members a row of each type is walked through; none for a type whose members hold nothing shown.
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Members = new();

    // The Id and Version of each aggregate and read face, as read off its public properties.
    private static readonly ConcurrentDictionary<Type, (PropertyInfo Id, PropertyInfo Version)?> Versioned = new();

    /// <summary>The version of the <paramref name="aggregate" /> keyed <paramref name="key" /> in <paramref name="data" />, or null.</summary>
    /// <param name="data">What the query handed its component.</param>
    /// <param name="aggregate">The aggregate's type.</param>
    /// <param name="face">Its read face, or null.</param>
    /// <param name="key">Its id.</param>
    /// <param name="projected">
    ///     Whether the query reads that aggregate alone, so a row of the app's own with an <c>Id</c> and a
    ///     <see cref="RowVersion" /> <c>Version</c> is its projection — with more than one read, whose it is cannot be told.
    /// </param>
    /// <returns>The version shown, or null when the data holds no row of that id.</returns>
    internal static RowVersion? Find(object? data, Type aggregate, Type? face, object key, bool projected = false) =>
        FindRow(data, aggregate, face, key, projected)?.Version;

    /// <summary>The row <see cref="Find" /> reads the version off, or null.</summary>
    internal static ShownRow? FindRow(object? data, Type aggregate, Type? face, object key, bool projected) =>
        data is null ? null : Walk(data, new Sought(aggregate, face, key, projected), 0, new HashSet<object>(ReferenceEqualityComparer.Instance));

    private static ShownRow? Walk(object value, Sought sought, int depth, HashSet<object> seen)
    {
        var type = value.GetType();
        if (sought.Aggregate.IsAssignableFrom(type) || (sought.Face is not null && sought.Face.IsAssignableFrom(type)))
        {
            return RowOf(value, type, sought.Key, whole: true);
        }

        // A projected row says its own id and version; one of another id may still hold the sought one further down.
        if (sought.Projected && !type.IsPrimitive && value is not string && RowOf(value, type, sought.Key, whole: false) is { } projected)
        {
            return projected;
        }

        if (depth >= Depth || type.IsPrimitive || type.IsEnum || value is string || !seen.Add(value))
        {
            return null;
        }

        if (value is IEnumerable items)
        {
            foreach (var item in items)
            {
                if (item is not null && Walk(item, sought, depth + 1, seen) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        foreach (var member in Members.GetOrAdd(type, MembersOf))
        {
            if (Read(member, value) is { } held && Walk(held, sought, depth + 1, seen) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static ShownRow? RowOf(object row, Type type, object key, bool whole) =>
        Versioned.GetOrAdd(type, IdAndVersion) is { } members
        && Equals(Read(members.Id, row), key)
        && Read(members.Version, row) is RowVersion shown
            ? new ShownRow(row, shown, whole)
            : null;

    // A row of the app's own (a record holding faces, a page of rows) is walked through its public properties; the BCL's
    // value types and the framework's own text hold no aggregate.
    [UnconditionalSuppressMessage(
        "Trimming", "IL2070",
        Justification = "A member trimmed away holds nothing the page could show: what is left is walked.")]
    private static PropertyInfo[] MembersOf(Type type) =>
        type.IsValueType && !type.IsGenericType && type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true
            ? []
            : [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static p => p.CanRead && p.GetIndexParameters().Length == 0 && !p.PropertyType.IsPrimitive)];

    [UnconditionalSuppressMessage(
        "Trimming", "IL2070",
        Justification = "An aggregate and its read face keep their public properties for EF Core (DataTrimming.Entity); a "
                        + "projected row's Id and Version are read by the code that shows and writes it, which keeps them.")]
    private static (PropertyInfo Id, PropertyInfo Version)? IdAndVersion(Type type) =>
        type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance) is { } id
        && type.GetProperty("Version", BindingFlags.Public | BindingFlags.Instance) is { PropertyType: var versionType } version
        && versionType == typeof(RowVersion)
            ? (id, version)
            : null;

    /// <summary>A row the aggregate is shown by.</summary>
    /// <param name="Row">The row.</param>
    /// <param name="Version">The version it holds.</param>
    /// <param name="Whole">Whether it is the aggregate or its read face, and not a row the app projected.</param>
    internal readonly record struct ShownRow(object Row, RowVersion Version, bool Whole);

    // What one walk looks for.
    private readonly record struct Sought(Type Aggregate, Type? Face, object Key, bool Projected);

    // A getter that throws holds nothing to show: the walk goes on past it.
    private static object? Read(PropertyInfo member, object row)
    {
        try
        {
            return member.GetValue(row);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }
}
