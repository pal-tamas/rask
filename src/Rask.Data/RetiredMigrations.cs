using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     What a migration does around the columns and tables <see cref="RetiredColumns" /> retires: the expand step's copies and
///     marks, the contract step's guard, and the rows a retired soft delete hid.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expand</b> — a column (or table) retired by this migration: a property that only moved to a new column is copied
///         into it; a <c>DeletedAt</c> beside an <c>ArchivedAt</c> is copied into it (the rows it stamped are archived); a
///         <c>DeletedAt</c> with no <c>ArchivedAt</c> on Rask.Auth's own tables has its stamped rows deleted, and on an app's
///         table a guard fails the migration while any are left (Rask never deletes an app's rows). Each retirement is marked
///         in the connection's session, so a drop of it in the same run is refused.
///     </para>
///     <para>
///         <b>Contract</b> — a column (or table) the snapshot marks retired, dropped: first refused if the migration that
///         retired it ran in this same run ("deploy the expand first"), then the soft-delete rules again — the old release
///         may have stamped rows during the overlap — then dropped. These steps are marked
///         <see cref="ContractAnnotation" />, so a model whose only difference from its snapshot is a pending contract has
///         no pending model change: the release running on that snapshot never reads what is retired.
///     </para>
///     <para>Linked into Rask.SqlServer, as Rask's migration differ is.</para>
/// </remarks>
internal static class RetiredMigrations
{
    /// <summary>On an operation of the contract step: not a model change of its own.</summary>
    internal const string ContractAnnotation = "Rask:Contract";

    private const string Deleted = "deletedat";
    private const string Archived = "archivedat";
    private const string Marks = "rask_retired_in_this_run";

    // The tables Rask.Auth maps, by the names it states (AuthModelBuilderExtensions): Rask's own rows to clean up.
    private static readonly HashSet<string> RaskTables = new(StringComparer.Ordinal) { "auth_sessions", "auth_passkeys" };

    /// <summary>The operations with the expand and contract steps around every retired column and table.</summary>
    /// <param name="operations">The differ's operations.</param>
    /// <param name="source">The snapshot's model.</param>
    /// <param name="target">The model.</param>
    /// <param name="provider">The provider's name.</param>
    /// <param name="sql">The provider's identifier quoting.</param>
    /// <returns>The operations, the same list when nothing is retired or dropped.</returns>
    internal static IReadOnlyList<MigrationOperation> Apply(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel? source, IRelationalModel target, string provider, ISqlGenerationHelper sql)
    {
        if (source is null)
        {
            return operations;
        }

        var steps = new Steps(provider, sql);
        var result = operations.ToList();
        Contract(result, source, target, steps);
        Legacy(result, source, target, steps);
        Expand(result, source, target, steps);
        return result;
    }

    /// <summary>Whether <paramref name="operation" /> belongs to a contract step: a retired column or table dropped, and its guards.</summary>
    /// <param name="operation">A differ operation.</param>
    /// <param name="source">The snapshot's model.</param>
    /// <returns>True for a contract step's operation.</returns>
    internal static bool IsContract(MigrationOperation operation, IRelationalModel source) => operation switch
    {
        _ when operation.FindAnnotation(ContractAnnotation) is not null => true,
        DropColumnOperation drop => IsRetired(source.FindTable(drop.Table, drop.Schema)?.FindColumn(drop.Name)),
        DropTableOperation drop => IsRetired(source.FindTable(drop.Name, drop.Schema)),
        _ => false,
    };

    // A drop of what the snapshot marks retired: guarded against the same run, its soft-deleted rows seen to, then dropped.
    private static void Contract(List<MigrationOperation> operations, IRelationalModel source, IRelationalModel target, Steps steps)
    {
        foreach (var drop in operations.OfType<DropColumnOperation>().Where(d => IsRetired(source.FindTable(d.Table, d.Schema)?.FindColumn(d.Name))).ToList())
        {
            var at = operations.IndexOf(drop);
            var before = new List<MigrationOperation> { steps.Guard(drop.Table, drop.Schema, drop.Name) };
            before.AddRange(SoftDelete(drop.Table, drop.Schema, drop.Name, target, steps, contract: true));
            operations.InsertRange(at, before.Select(AsContract));
        }

        foreach (var drop in operations.OfType<DropTableOperation>().Where(d => IsRetired(source.FindTable(d.Name, d.Schema))).ToList())
        {
            operations.Insert(operations.IndexOf(drop), AsContract(steps.Guard(drop.Name, drop.Schema, column: null)));
        }
    }

    // A column dropped that no snapshot retired (a model that never went through the expand step, a context without
    // migrations): ArchivedAt filled from it first, or its soft-deleted rows seen to.
    private static void Legacy(List<MigrationOperation> operations, IRelationalModel source, IRelationalModel target, Steps steps)
    {
        foreach (var drop in operations.OfType<DropColumnOperation>()
                     .Where(d => Is(d.Name, Deleted) && source.FindTable(d.Table, d.Schema)?.FindColumn(d.Name) is { IsNullable: true } was && !IsRetired(was))
                     .ToList())
        {
            var archive = ArchiveOf(target, drop.Table, drop.Schema);
            if (archive is not null &&
                operations.OfType<AddColumnOperation>().FirstOrDefault(a => Same(a.Table, a.Schema, drop.Table, drop.Schema) && Is(a.Name, Archived)) is { } add)
            {
                // The ArchivedAt is there before the stamps are copied into it, and the stamps are copied before they go.
                operations.Remove(add);
                operations.InsertRange(operations.IndexOf(drop), [add, steps.Archive(drop.Table, drop.Schema, drop.Name, archive, onlyUnarchived: false)]);
                continue;
            }

            operations.InsertRange(FirstOn(operations, drop.Table, drop.Schema), SoftDelete(drop.Table, drop.Schema, drop.Name, target, steps, contract: false));
        }
    }

    // What this migration retires: copied where the property moved, the soft delete's rows seen to, and marked for the run.
    private static void Expand(List<MigrationOperation> operations, IRelationalModel source, IRelationalModel target, Steps steps)
    {
        var after = new List<MigrationOperation>();
        foreach (var table in target.Tables)
        {
            var was = source.FindTable(table.Name, table.Schema);
            if (IsRetired(table))
            {
                if (was is not null && !IsRetired(was))
                {
                    after.Add(steps.Mark(table.Name, table.Schema, column: null));
                }

                continue;
            }

            foreach (var column in table.Columns.Where(c => IsRetired(c) && was?.FindColumn(c.Name) is { } before && !IsRetired(before)))
            {
                after.AddRange(Moved(table, column, operations, steps));
                after.AddRange(SoftDelete(table.Name, table.Schema, column.Name, target, steps, contract: false));
                after.Add(steps.Mark(table.Name, table.Schema, column.Name));
            }
        }

        if (after.Count == 0)
        {
            return;
        }

        var seeds = operations.FindIndex(static o => o is InsertDataOperation or UpdateDataOperation or DeleteDataOperation);
        operations.InsertRange(seeds < 0 ? operations.Count : seeds, after);
    }

    // A retired column whose property now maps another column of the table — a rename — copied into it.
    private static IEnumerable<MigrationOperation> Moved(ITable table, IColumn retired, List<MigrationOperation> operations, Steps steps)
    {
        var property = retired.PropertyMappings.Select(static m => m.Property.FindAnnotation(RetiredColumns.Annotation)?.Value as string).FirstOrDefault(static p => p is not null);
        var moved = table.Columns.FirstOrDefault(c => !IsRetired(c) && c.PropertyMappings.Any(m => string.Equals(m.Property.Name, property, StringComparison.Ordinal)));
        if (moved is not null && operations.OfType<AddColumnOperation>().Any(a => Same(a.Table, a.Schema, table.Name, table.Schema) && string.Equals(a.Name, moved.Name, StringComparison.Ordinal)))
        {
            yield return steps.Copy(table.Name, table.Schema, retired.Name, moved.Name);
        }
    }

    // A soft delete's DeletedAt leaving the model: into the ArchivedAt beside it, else Rask's own rows deleted and an app's
    // table guarded.
    private static IEnumerable<MigrationOperation> SoftDelete(string table, string? schema, string column, IRelationalModel target, Steps steps, bool contract)
    {
        if (!Is(column, Deleted))
        {
            yield break;
        }

        if (ArchiveOf(target, table, schema) is { } archive)
        {
            yield return steps.Archive(table, schema, column, archive, onlyUnarchived: contract);
        }
        else if (RaskTables.Contains(table))
        {
            yield return steps.DeleteStamped(table, schema, column);
        }
        else
        {
            yield return steps.RefuseStamped(table, schema, column);
        }
    }

    private static string? ArchiveOf(IRelationalModel model, string table, string? schema) =>
        model.FindTable(table, schema)?.Columns.FirstOrDefault(static c => Is(c.Name, Archived) && !IsRetired(c))?.Name;

    private static MigrationOperation AsContract(MigrationOperation operation)
    {
        operation.AddAnnotation(ContractAnnotation, true);
        return operation;
    }

    private static int FirstOn(List<MigrationOperation> operations, string table, string? schema)
    {
        var first = operations.FindIndex(o => o is ITableMigrationOperation t && Same(t.Table, t.Schema, table, schema));
        return first < 0 ? operations.Count : first;
    }

    private static bool IsRetired(IColumn? column) =>
        column is not null && column.PropertyMappings.Any(static m => RetiredColumns.IsRetired(m.Property));

    private static bool IsRetired(ITable? table) =>
        table is not null && table.EntityTypeMappings.Any(static m => RetiredColumns.IsRetired(m.TypeBase));

    private static bool Same(string table, string? schema, string otherTable, string? otherSchema) =>
        string.Equals(table, otherTable, StringComparison.Ordinal) && string.Equals(schema, otherSchema, StringComparison.Ordinal);

    // DeletedAt, deleted_at, DELETED_AT (ArchivedAt likewise): the name, whatever the app's naming made of it.
    private static bool Is(string name, string column) =>
        string.Equals(name.Replace("_", "", StringComparison.Ordinal), column, StringComparison.OrdinalIgnoreCase);

    // The statements, in the provider's own words.
    private sealed class Steps(string provider, ISqlGenerationHelper sql)
    {
        private bool Sqlite => string.Equals(provider, ProviderNames.Sqlite, StringComparison.Ordinal);

        private bool SqlServer => string.Equals(provider, ProviderNames.SqlServer, StringComparison.Ordinal);

        public SqlOperation Copy(string table, string? schema, string from, string to) => new()
        {
            Sql = $"UPDATE {sql.DelimitIdentifier(table, schema)} SET {sql.DelimitIdentifier(to)} = {sql.DelimitIdentifier(from)};",
        };

        public SqlOperation Archive(string table, string? schema, string deleted, string archived, bool onlyUnarchived) => new()
        {
            Sql = $"UPDATE {sql.DelimitIdentifier(table, schema)} SET {sql.DelimitIdentifier(archived)} = {sql.DelimitIdentifier(deleted)} "
                  + $"WHERE {sql.DelimitIdentifier(deleted)} IS NOT NULL"
                  + (onlyUnarchived ? $" AND {sql.DelimitIdentifier(archived)} IS NULL;" : ";"),
        };

        public SqlOperation DeleteStamped(string table, string? schema, string column) => new()
        {
            Sql = $"DELETE FROM {sql.DelimitIdentifier(table, schema)} WHERE {sql.DelimitIdentifier(column)} IS NOT NULL;",
        };

        // Fails the migration while the app's table holds a row its retired soft delete hid.
        public SqlOperation RefuseStamped(string table, string? schema, string column) => Fail(
            $"SELECT 1 FROM {sql.DelimitIdentifier(table, schema)} WHERE {sql.DelimitIdentifier(column)} IS NOT NULL",
            $"{Shown(table, schema)} still holds rows its soft delete hid ({column} set), and this migration stops hiding them. "
            + "Keep them archived (declare `public Moment? ArchivedAt { get; }`) or delete them (X.DeleteWhere(x => …)) first, then migrate again.");

        // Marks in the connection's session that this run retired the column (or table).
        public SqlOperation Mark(string table, string? schema, string? column)
        {
            var retired = Literal(Retired(table, schema, column));
            return new SqlOperation
            {
                Sql = SqlServer
                    ? $"IF OBJECT_ID('tempdb..#{Marks}') IS NULL CREATE TABLE #{Marks} (retired nvarchar(400) NOT NULL); INSERT INTO #{Marks} (retired) VALUES ({retired});"
                    : $"CREATE TEMP TABLE IF NOT EXISTS {Marks} (retired TEXT NOT NULL); INSERT INTO {Marks} (retired) VALUES ({retired});",
            };
        }

        // Refuses to drop what this same run retired: the expand step has to be deployed first, on its own.
        public SqlOperation Guard(string table, string? schema, string? column)
        {
            var retired = Retired(table, schema, column);
            var message = $"This migration drops {retired}, and the migration that retired it ran in this same run. Deploy the "
                          + "migration that retired it first, on its own, so the release before it can stop writing it; the next "
                          + "deploy drops it.";
            var marked = SqlServer
                ? $"SELECT 1 FROM #{Marks} WHERE retired = {Literal(retired)}"
                : $"SELECT 1 FROM {Marks} WHERE retired = {Literal(retired)}";
            return SqlServer
                ? new SqlOperation
                {
                    Sql = $"IF OBJECT_ID('tempdb..#{Marks}') IS NOT NULL BEGIN IF EXISTS ({marked}) THROW 50000, {Literal(message)}, 1; END;",
                }
                : Fail(marked, message, prepare: $"CREATE TEMP TABLE IF NOT EXISTS {Marks} (retired TEXT NOT NULL); ");
        }

        // A statement that fails with the message when the query finds a row: THROW on SQL Server, RAISE in a DO block on
        // PostgreSQL, and on SQLite a CHECK named by the message that the count breaks.
        private SqlOperation Fail(string query, string message, string? prepare = null)
        {
            if (SqlServer)
            {
                return new SqlOperation { Sql = $"IF EXISTS ({query}) THROW 50000, {Literal(message)}, 1;" };
            }

            if (Sqlite)
            {
                return new SqlOperation
                {
                    Sql = prepare
                          + "CREATE TEMP TABLE rask_migration_guard (found INTEGER CONSTRAINT " + sql.DelimitIdentifier(message) + " CHECK (found = 0)); "
                          + $"INSERT INTO rask_migration_guard (found) SELECT COUNT(*) FROM ({query}); DROP TABLE rask_migration_guard;",
                };
            }

            // The marks' table may not be there: asked for first, its query planned only once it is.
            var check = prepare is null
                ? $"IF EXISTS ({query}) THEN RAISE EXCEPTION {Literal(message)}; END IF;"
                : $"IF to_regclass('pg_temp.{Marks}') IS NOT NULL THEN IF EXISTS ({query}) THEN RAISE EXCEPTION {Literal(message)}; END IF; END IF;";
            return new SqlOperation { Sql = $"DO $rask$ BEGIN {check} END $rask$;" };
        }

        private static string Retired(string table, string? schema, string? column) =>
            Shown(table, schema) + (column is null ? "" : "." + column);

        private static string Shown(string table, string? schema) => schema is null ? table : schema + "." + table;

        private string Literal(string text) =>
            (SqlServer ? "N'" : "'") + text.Replace("'", "''", StringComparison.Ordinal) + "'";
    }
}
