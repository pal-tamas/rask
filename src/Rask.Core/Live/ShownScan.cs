using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Values;

namespace Rask.Core.Live;

/// <summary>
///     Finds the version an aggregate is shown at in what a query handed its component: the aggregate itself or its read
///     face, alone, in a list, or held by a row or a page of rows — up to three members deep.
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
    /// <returns>The version shown, or null when the data holds no row of that id.</returns>
    internal static RowVersion? Find(object? data, Type aggregate, Type? face, object key) =>
        data is null ? null : Walk(data, aggregate, face, key, 0, new HashSet<object>(ReferenceEqualityComparer.Instance));

    private static RowVersion? Walk(object value, Type aggregate, Type? face, object key, int depth, HashSet<object> seen)
    {
        var type = value.GetType();
        if (aggregate.IsAssignableFrom(type) || (face is not null && face.IsAssignableFrom(type)))
        {
            return VersionOf(value, type, key);
        }

        if (depth >= Depth || type.IsPrimitive || type.IsEnum || value is string || !seen.Add(value))
        {
            return null;
        }

        if (value is IEnumerable items)
        {
            foreach (var item in items)
            {
                if (item is not null && Walk(item, aggregate, face, key, depth + 1, seen) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        foreach (var member in Members.GetOrAdd(type, MembersOf))
        {
            if (Read(member, value) is { } held && Walk(held, aggregate, face, key, depth + 1, seen) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static RowVersion? VersionOf(object row, Type type, object key) =>
        Versioned.GetOrAdd(type, IdAndVersion) is { } members
        && Equals(Read(members.Id, row), key)
        && Read(members.Version, row) is RowVersion shown
            ? shown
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
        Justification = "An aggregate and its read face keep their public properties for EF Core (DataTrimming.Entity).")]
    private static (PropertyInfo Id, PropertyInfo Version)? IdAndVersion(Type type) =>
        type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance) is { } id
        && type.GetProperty("Version", BindingFlags.Public | BindingFlags.Instance) is { PropertyType: var versionType } version
        && versionType == typeof(RowVersion)
            ? (id, version)
            : null;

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
