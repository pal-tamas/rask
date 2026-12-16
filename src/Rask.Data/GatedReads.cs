using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     A read face's members that carry a gated member of the aggregate behind it (<c>b.Gated(…)</c>): emptied on every row
///     a query hands back while the gate is shut, so a page — and the wire to a browser — never sees what the work in
///     flight may not write. A gated <c>References</c> is emptied as its column (<c>CheckedAtId</c>) and as the navigation
///     the face joins through it (<c>CheckedAt</c>), to an aggregate or to a child of one.
/// </summary>
/// <remarks>Rows a query projects with <c>Select</c> are its own shape, and are not touched.</remarks>
internal static class GatedReads
{
    private static readonly ConcurrentDictionary<Type, (Type Entity, string Member, string Gated)[]> Columns = new();

    /// <summary>Empties the gated members of <paramref name="result" /> — one row, a list of them, or anything else, left alone.</summary>
    internal static void Hide<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(DbContext context, object? result)
    {
        if (!GatedMembers.Any || result is null)
        {
            return;
        }

        var gated = Columns.GetOrAdd(typeof(TRead), static read => Of(read));
        if (gated.Length == 0)
        {
            return;
        }

        // A column, or a value object of several values kept as itself (a complex property): either one the face can empty.
        var face = context.Model.FindEntityType(typeof(TRead));
        var shut = gated
            .Where(static g => GeneratedGates.IsShut(g.Entity, g.Gated))
            .Select(g => Emptiable(face, g.Member))
            .Where(static p => p is not null)
            .ToList();
        if (shut.Count == 0)
        {
            return;
        }

        IEnumerable<TRead> rows = [];
        if (result is TRead one)
        {
            rows = [one];
        }
        else if (result is IEnumerable many)
        {
            rows = many.OfType<TRead>();
        }

        foreach (var row in rows)
        {
            foreach (var property in shut)
            {
                // The member the read face maps, through its setter or, for a get-only one, its backing field.
                if (property!.PropertyInfo is { CanWrite: true } settable)
                {
                    settable.SetValue(row, null);
                }
                else
                {
                    property.FieldInfo?.SetValue(row, null);
                }
            }
        }
    }

    // The face's member that can hold nothing: a nullable column, a nullable complex property, or a reference's navigation.
    private static IPropertyBase? Emptiable(IEntityType? face, string member)
    {
        if (face?.FindProperty(member) is { IsNullable: true } column)
        {
            return column;
        }

        if (face?.FindComplexProperty(member) is { IsNullable: true } complex)
        {
            return complex;
        }

        return face?.FindNavigation(member) is { IsCollection: false } navigation ? navigation : null;
    }

    // The read face's members whose write path starts at a gated member: `Card`, or `Card.Value` held as `Card`; a gated
    // References's column (`CheckedAtId`) and the navigation the face joins through it (`CheckedAt`).
    private static (Type Entity, string Member, string Gated)[] Of(Type read)
    {
        if (ReadModelRegistry.MappingOf(read) is not { } mapping)
        {
            return [];
        }

        var gated = GatedMembers.Of(mapping.WriteType)
            .Select(g => (Name: g.Key, Path: ReferencesKeys.Find(mapping.WriteType, g.Key)?.KeyName ?? g.Key))
            .ToList();
        var columns = mapping.Columns.Select(c => (c.Member, Gated: GatedAt(gated, c.Path, nested: true)));
        var navigations = mapping.References.Select(r => (Member: r.Navigation, Gated: GatedAt(gated, r.ForeignKey, nested: false)));
        return [.. columns.Concat(navigations).Where(static m => m.Gated is not null).Select(m => (mapping.WriteType, m.Member, m.Gated!))];
    }

    // The gated member whose column is at `path` — or, nested, holds it as a part (`Card.Value`).
    private static string? GatedAt(List<(string Name, string Path)> gated, string path, bool nested) =>
        gated.Where(g => string.Equals(path, g.Path, StringComparison.Ordinal) ||
                         (nested && path.StartsWith(g.Path + ".", StringComparison.Ordinal)))
            .Select(static g => g.Name)
            .FirstOrDefault();
}
