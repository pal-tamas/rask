using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>
///     The read face of a row a save deletes, as it was read — what an <c>XDeleted</c> carries as <c>Was</c>, since the
///     row is gone once the event is heard: its columns and value objects, its collections of values, and its children
///     as the aggregate held them. Navigations to other aggregates are left unloaded.
/// </summary>
internal static class ReadSnapshot
{
    // The same ceiling the rest of the save walks children with.
    private const int Deepest = 4;

    /// <summary>The read face of <paramref name="entry" />'s row as it was read.</summary>
    /// <param name="entry">The row being deleted.</param>
    /// <returns>Its read face, or null when it has none.</returns>
    internal static object? Of(EntityEntry entry) => Of(entry.Context, entry.Entity, 0);

    private static object? Of(DbContext context, object entity, int depth)
    {
        if (ReadModelRegistry.MappingForWrite(entity.GetType()) is not { } mapping)
        {
            return null;
        }

        var read = Activator.CreateInstance(mapping.ReadType)!;
        var entry = context.Entry(entity);
        foreach (var column in mapping.Columns)
        {
            if (Value(entry, column.Path, out var value))
            {
                Set(mapping.ReadType, read, column.Member, value);
            }
        }

        foreach (var member in mapping.ValueCollections.Select(static values => values.Member))
        {
            if (mapping.WriteType.GetProperty(member)?.GetValue(entity) is IEnumerable held)
            {
                Fill(mapping.ReadType, read, member, held.Cast<object?>());
            }
        }

        if (depth < Deepest)
        {
            foreach (var collection in mapping.Children.Select(static child => child.Collection))
            {
                if (mapping.WriteType.GetProperty(collection)?.GetValue(entity) is IEnumerable rows)
                {
                    Fill(mapping.ReadType, read, collection, rows.Cast<object>().Select(row => Of(context, row, depth + 1)));
                }
            }
        }

        return read;
    }

    // A column as the row was read; a value object kept whole as the aggregate holds it. A path into one (the columns of a
    // value object holding a secret) is left out: a secret has no place in an event.
    private static bool Value(EntityEntry entry, string path, out object? value)
    {
        value = null;
        if (path.Contains('.', StringComparison.Ordinal))
        {
            return false;
        }

        if (entry.Metadata.FindProperty(path) is not null)
        {
            var property = entry.Property(path);
            value = entry.State is EntityState.Added ? property.CurrentValue : property.OriginalValue;
            return true;
        }

        if (entry.Metadata.FindComplexProperty(path) is { PropertyInfo: { } info })
        {
            value = info.GetValue(entry.Entity);
            return true;
        }

        return false;
    }

    private static void Set([DynamicallyAccessedMembers(DataTrimming.Entity)] Type readType, object read, string member, object? value)
    {
        if (readType.GetProperty(member) is { CanWrite: true } property &&
            (value is null ? !property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null
                : property.PropertyType.IsInstanceOfType(value)))
        {
            property.SetValue(read, value);
        }
    }

    private static void Fill([DynamicallyAccessedMembers(DataTrimming.Entity)] Type readType, object read, string member, IEnumerable<object?> items)
    {
        if (readType.GetProperty(member)?.GetValue(read) is not IList list)
        {
            return;
        }

        foreach (var item in items.OfType<object>())
        {
            list.Add(item);
        }
    }
}
