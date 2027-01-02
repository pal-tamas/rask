using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>
///     A table or column of a migration's target as the database still has it — in the source model, under the name a
///     rename in the same migration moves it from — for a rewrite step that compares the two (<see cref="MomentsInUtc" />,
///     <see cref="GuidsInLowerCase" />).
/// </summary>
internal static class SourceSchema
{
    /// <summary>The table the database has: the one the migration renames to <paramref name="table" />, or else the one of the same name.</summary>
    internal static ITable? Table(IRelationalModel source, ITable table, IReadOnlyList<MigrationOperation> operations) =>
        operations.OfType<RenameTableOperation>()
            .Where(r => string.Equals(r.NewName ?? r.Name, table.Name, StringComparison.Ordinal) &&
                        string.Equals(r.NewSchema ?? r.Schema, table.Schema, StringComparison.Ordinal))
            .Select(r => source.FindTable(r.Name, r.Schema))
            .FirstOrDefault(static t => t is not null)
        ?? source.FindTable(table.Name, table.Schema);

    /// <summary>The column the database has: the one the migration renames to <paramref name="column" />, or else the one of the same name.</summary>
    internal static IColumn? Column(ITable before, ITable table, IColumn column, IReadOnlyList<MigrationOperation> operations) =>
        operations.OfType<RenameColumnOperation>()
            .Where(r => string.Equals(r.NewName, column.Name, StringComparison.Ordinal) &&
                        string.Equals(r.Schema, table.Schema, StringComparison.Ordinal) &&
                        (string.Equals(r.Table, table.Name, StringComparison.Ordinal) || string.Equals(r.Table, before.Name, StringComparison.Ordinal)))
            .Select(r => before.FindColumn(r.Name))
            .FirstOrDefault(static c => c is not null)
        ?? before.FindColumn(column.Name);
}
