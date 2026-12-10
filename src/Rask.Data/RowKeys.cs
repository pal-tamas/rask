using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The columns by which a row names an aggregate a type argument of <c>Unique&lt;T, …&gt;</c> or <c>IExclusive&lt;…&gt;</c>
///     names: the key to the parent that holds it in a collection, or its one reference to it — a <c>BelongsTo</c>, a
///     <c>HasOne</c> — or else a property named for it (<c>ProviderId</c>).
/// </summary>
internal static class RowKeys
{
    /// <summary>The columns, and whether they are the parent's key; or why there are none.</summary>
    /// <param name="entityType">The row's entity.</param>
    /// <param name="aggregate">The aggregate the type argument names.</param>
    /// <returns>The property names and whether they are the parent's, or the reason none are found.</returns>
    internal static (IReadOnlyList<string> Columns, bool IsParent, string? Why) Of(IReadOnlyEntityType entityType, Type aggregate)
    {
        var keys = entityType.GetForeignKeys().Where(k => aggregate.IsAssignableFrom(k.PrincipalEntityType.ClrType)).ToList();
        if (keys.Count == 1)
        {
            return ([.. keys[0].Properties.Select(static p => p.Name)], keys[0].PrincipalToDependent is { IsCollection: true }, null);
        }

        if (keys.Count > 1)
        {
            return ([], false, $"names {aggregate.Name}, which the row refers to more than once");
        }

        return entityType.FindProperty(aggregate.Name + "Id") is { } named
            ? ([named.Name], false, null)
            : ([], false, $"names {aggregate.Name}, which the row neither belongs to nor refers to");
    }
}
