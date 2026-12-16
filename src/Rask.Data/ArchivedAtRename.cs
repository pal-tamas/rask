using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>
///     The <c>DeletedAt</c> of a retired soft delete, turned into the <c>ArchivedAt</c> that replaces it: the column is
///     renamed, not dropped and added, so a row deleted before is archived after — still hidden from a list, and kept.
/// </summary>
/// <remarks>
///     <para>
///         EF Core pairs an old column with a new one by name or by the property mapped to it, and the two have neither in
///         common, so its differ drops <c>DeletedAt</c> — with every stamp it held — and adds an empty <c>ArchivedAt</c>.
///         A drop of a nullable <c>DeletedAt</c> and an add of a nullable <c>ArchivedAt</c> on the same table are one
///         <c>RenameColumn</c> here, in the naming the app has (<c>deleted_at</c> → <c>archived_at</c> too), and an
///         <c>AlterColumn</c> after it when the store type moved.
///     </para>
///     <para>Linked into Rask.SqlServer, as Rask's migration differ is.</para>
/// </remarks>
internal static class ArchivedAtRename
{
    private const string Deleted = "deletedat";
    private const string Archived = "archivedat";

    /// <summary><paramref name="operations" />, each dropped <c>DeletedAt</c> and added <c>ArchivedAt</c> of one table a rename.</summary>
    /// <param name="operations">The differ's operations.</param>
    /// <param name="source">The model migrated from, which knows the dropped column's type.</param>
    /// <returns>The operations, the same list when there is nothing to pair.</returns>
    internal static IReadOnlyList<MigrationOperation> Apply(IReadOnlyList<MigrationOperation> operations, IRelationalModel? source)
    {
        if (source is null)
        {
            return operations;
        }

        var pairs = new Dictionary<DropColumnOperation, (AddColumnOperation Add, IColumn Was)>();
        var taken = new HashSet<AddColumnOperation>();
        foreach (var drop in operations.OfType<DropColumnOperation>().Where(static d => Is(d.Name, Deleted)))
        {
            var add = operations.OfType<AddColumnOperation>().FirstOrDefault(a =>
                !taken.Contains(a) && a.IsNullable && Is(a.Name, Archived) && a.Name.Contains('_') == drop.Name.Contains('_') &&
                string.Equals(a.Table, drop.Table, StringComparison.Ordinal) && string.Equals(a.Schema, drop.Schema, StringComparison.Ordinal));
            if (add is not null && ColumnOf(source, drop) is { IsNullable: true } was)
            {
                taken.Add(add);
                pairs[drop] = (add, was);
            }
        }

        if (pairs.Count == 0)
        {
            return operations;
        }

        var renamed = new List<MigrationOperation>(operations.Count);
        foreach (var operation in operations)
        {
            if (operation is AddColumnOperation add && taken.Contains(add))
            {
                continue;
            }

            if (operation is not DropColumnOperation drop || !pairs.TryGetValue(drop, out var pair))
            {
                renamed.Add(operation);
                continue;
            }

            renamed.Add(new RenameColumnOperation { Table = drop.Table, Schema = drop.Schema, Name = drop.Name, NewName = pair.Add.Name });
            if (!string.Equals(pair.Was.StoreType, pair.Add.ColumnType, StringComparison.OrdinalIgnoreCase))
            {
                renamed.Add(Altered(pair.Add, pair.Was));
            }
        }

        return renamed;
    }

    // DeletedAt, deleted_at, DELETED_AT: the name, whatever the app's naming made of it.
    private static bool Is(string name, string column) =>
        string.Equals(name.Replace("_", "", StringComparison.Ordinal), column, StringComparison.OrdinalIgnoreCase);

    private static IColumn? ColumnOf(IRelationalModel source, DropColumnOperation drop) =>
        source.FindTable(drop.Table, drop.Schema)?.FindColumn(drop.Name);

    // The renamed column, moved to the type the ArchivedAt is stored as.
    private static AlterColumnOperation Altered(AddColumnOperation add, IColumn was)
    {
        var altered = new AlterColumnOperation
        {
            Table = add.Table,
            Schema = add.Schema,
            Name = add.Name,
            ClrType = add.ClrType,
            ColumnType = add.ColumnType,
            IsNullable = add.IsNullable,
            IsUnicode = add.IsUnicode,
            MaxLength = add.MaxLength,
            Precision = add.Precision,
            Scale = add.Scale,
            Collation = add.Collation,
            Comment = add.Comment,
            OldColumn = new AddColumnOperation
            {
                Table = add.Table,
                Schema = add.Schema,
                Name = add.Name,
                ClrType = was.ProviderClrType,
                ColumnType = was.StoreType,
                IsNullable = was.IsNullable,
            },
        };
        altered.AddAnnotations(add.GetAnnotations());
        return altered;
    }
}
