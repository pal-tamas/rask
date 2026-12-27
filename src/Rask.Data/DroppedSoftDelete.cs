using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     The <c>DeletedAt</c> of a retired soft delete, dropped rather than renamed to an <c>ArchivedAt</c>: the rows it
///     stamped are deleted first, so a row deleted before the upgrade stays deleted after it — a signed-out session, a
///     removed passkey — rather than coming back once nothing hides it.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="ArchivedAtRename" /> keeps the rows of a table that archives now. A table that does not — Rask.Auth's
///         <c>auth_sessions</c> and <c>auth_passkeys</c>, an app's aggregate that stopped keeping rows — loses the column,
///         and with it the only mark of what was deleted: every delete is a real delete now, so those rows are deleted.
///         A row something still refers to stops the migration on its foreign key, before anything is dropped: such a
///         table declares <c>ArchivedAt</c> instead.
///     </para>
///     <para>
///         The delete runs before the first operation on the table, under the name the table has there — before a SQLite
///         table rebuild, which takes the rows as they are.
///     </para>
///     <para>Linked into Rask.SqlServer, as Rask's migration differ is.</para>
/// </remarks>
internal static class DroppedSoftDelete
{
    private const string Deleted = "deletedat";
    private const string Archived = "archivedat";

    /// <summary>
    ///     <paramref name="operations" /> with the delete of the stamped rows before each dropped nullable <c>DeletedAt</c>
    ///     of a table the migration keeps.
    /// </summary>
    /// <param name="operations">The differ's operations, after <see cref="ArchivedAtRename" />.</param>
    /// <param name="source">The model migrated from, which knows the dropped column.</param>
    /// <param name="sql">The provider's identifier quoting.</param>
    /// <returns>The operations, the same list when no soft delete's stamp is dropped.</returns>
    internal static IReadOnlyList<MigrationOperation> Apply(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel? source, ISqlGenerationHelper sql)
    {
        if (source is null)
        {
            return operations;
        }

        // A table dropped goes with its rows; one that gains an ArchivedAt (in a naming the rename did not pair) keeps them.
        var left = operations.OfType<DropTableOperation>().Select(static d => (d.Name, d.Schema))
            .Concat(operations.OfType<AddColumnOperation>().Where(static a => Is(a.Name, Archived)).Select(static a => (Name: a.Table, a.Schema)))
            .ToHashSet();
        var stamps = operations.OfType<DropColumnOperation>()
            .Where(d => Is(d.Name, Deleted) && !left.Contains((d.Table, d.Schema)) &&
                        source.FindTable(d.Table, d.Schema)?.FindColumn(d.Name) is { IsNullable: true })
            .ToList();
        if (stamps.Count == 0)
        {
            return operations;
        }

        var result = operations.ToList();
        foreach (var stamp in stamps)
        {
            var first = result.FindIndex(o => o is ITableMigrationOperation t &&
                                              string.Equals(t.Table, stamp.Table, StringComparison.Ordinal) &&
                                              string.Equals(t.Schema, stamp.Schema, StringComparison.Ordinal));
            result.Insert(first < 0 ? result.IndexOf(stamp) : first, new SqlOperation
            {
                Sql = $"DELETE FROM {sql.DelimitIdentifier(stamp.Table, stamp.Schema)} WHERE {sql.DelimitIdentifier(stamp.Name)} IS NOT NULL;",
            });
        }

        return result;
    }

    // DeletedAt, deleted_at, DELETED_AT (ArchivedAt likewise): the name, whatever the app's naming made of it.
    private static bool Is(string name, string column) =>
        string.Equals(name.Replace("_", "", StringComparison.Ordinal), column, StringComparison.OrdinalIgnoreCase);
}
