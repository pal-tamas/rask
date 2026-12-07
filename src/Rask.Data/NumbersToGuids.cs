using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     An app's integer key turned into a <see cref="Guid" /> in place — the key and every column that holds one of its
///     numbers — with each number <c>n</c> carried as <c>TenantNumber.ToGuid(n)</c>
///     (<c>00000000-0000-0000-0000-00000000001b</c> for 27): the Guid Rask already writes for a numbered tenant or user in an
///     outbox message, a job or a claim, so those name the same row after the move with nothing rewritten.
/// </summary>
/// <remarks>
///     <para>
///         The differ marks each <see cref="AlterColumnOperation" /> that turns an integer column into a Guid one with
///         <see cref="Annotation" />, which the migration file keeps (<c>.Annotation("Rask:NumberToGuid", true)</c>), so the
///         migration <c>rask db add</c> writes is the whole move: no SQL in it, nothing to edit. A table a battery rebuilds
///         (<see cref="StoreKeyRebuild" />) is not one: its operations were replaced before.
///     </para>
///     <para>
///         No provider alters an integer column into a Guid one — SQL Server refuses <c>int</c> to <c>uniqueidentifier</c>
///         and an identity, PostgreSQL has no cast to <c>uuid</c> — so on SQL Server and PostgreSQL each marked column is
///         moved through a column of its own, in the migration's transaction: the keys, indexes and foreign keys over it
///         dropped (as the target model names them, where the database has them), the new column added and filled, the old
///         one dropped, the new one renamed and made <c>NOT NULL</c>, and everything dropped made again from the target model.
///         SQLite rebuilds each table as it always does — copying the numbers into the text column — and the numbers are
///         then written as Guids, the foreign keys deferred to the commit.
///     </para>
///     <para>
///         A marked migration is exclusive (<see cref="ExclusiveMigrations" />): an older version beside it would go on
///         writing numbers.
///     </para>
/// </remarks>
internal static class NumbersToGuids
{
    /// <summary>The annotation on an <see cref="AlterColumnOperation" /> whose numbers turn into Guids.</summary>
    internal const string Annotation = "Rask:NumberToGuid";

    // The column a number moves through on SQL Server and PostgreSQL, renamed to the column's own name at the end.
    private const string Moving = "_rask_guid";

    /// <summary>Whether <paramref name="operation" /> turns a column of numbers into Guids.</summary>
    internal static bool IsMarked(MigrationOperation operation) =>
        operation is AlterColumnOperation && operation[Annotation] is true;

    /// <summary>
    ///     Marks every <see cref="AlterColumnOperation" /> of <paramref name="operations" /> that turns an integer column into
    ///     one <paramref name="target" /> keeps a Guid in.
    /// </summary>
    internal static void Mark(IReadOnlyList<MigrationOperation> operations, IRelationalModel target)
    {
        foreach (var alter in operations.OfType<AlterColumnOperation>())
        {
            if (IsInteger(alter.OldColumn.ClrType) &&
                target.FindTable(alter.Table, alter.Schema)?.FindColumn(alter.Name) is { } column &&
                HoldsGuid(column))
            {
                alter[Annotation] = true;
            }
        }
    }

    /// <summary>
    ///     <paramref name="operations" /> with every marked column moved through a column of its own (SQL Server and
    ///     PostgreSQL), or as they are when none is marked.
    /// </summary>
    /// <param name="operations">The migration's operations.</param>
    /// <param name="model">The migration's target model, whose keys, indexes and foreign keys are made again.</param>
    /// <param name="provider">The provider's name.</param>
    /// <param name="sql">The provider's SQL helper.</param>
    /// <exception cref="InvalidOperationException">A column is marked and there is no target model.</exception>
    internal static IReadOnlyList<MigrationOperation> Moved(
        IReadOnlyList<MigrationOperation> operations, IModel? model, string provider, ISqlGenerationHelper sql)
    {
        var marked = operations.Where(IsMarked).Cast<AlterColumnOperation>().ToList();
        if (marked.Count == 0)
        {
            return operations;
        }

        if (model is null)
        {
            throw NoModel(marked[0]);
        }

        var target = model.GetRelationalModel();
        var created = operations.OfType<CreateTableOperation>().Select(static c => (c.Name, c.Schema)).ToHashSet();
        var over = Constraints.Over(target, marked.Select(static a => (a.Table, a.Schema, a.Name)).ToHashSet(), created);
        var dialect = new Dialect(provider, sql);

        var result = new List<MigrationOperation>(operations.Count);
        var at = -1;
        foreach (var operation in operations)
        {
            if (at < 0 && (IsMarked(operation) || MakesSomething(operation)))
            {
                at = result.Count;
            }

            if (!IsMarked(operation) && !over.Replaces(operation))
            {
                result.Add(operation);
            }
        }

        // SQL Server: the layout the column must hold where the block runs. A rewrite of every Guid between the native
        // layout and the time-ordered one that comes after it (GuidOrderRewrite) turns what is written here as it does
        // every other Guid, so the block writes the layout the database still has.
        var orderedByTime = string.Equals(model.FindAnnotation(SqlServerGuidOrder.Annotation)?.Value as string, SqlServerGuidOrder.ByTime, StringComparison.Ordinal);
        var rewrittenAfter = result.Skip(at).Any(static o => o is SqlOperation { Sql: { } s } && s.StartsWith(GuidOrderRewrite.Marker, StringComparison.Ordinal));
        var stored = orderedByTime != rewrittenAfter;

        result.InsertRange(at, Block(marked, over, target, dialect, stored));
        return result;
    }

    /// <summary>
    ///     The statement that writes the numbers SQLite's table rebuilds copied into each marked text column as Guids, or
    ///     null when none is marked. It runs after the rebuilds, with the foreign keys deferred to the commit.
    /// </summary>
    internal static SqlOperation? RewrittenOnSqlite(IReadOnlyList<MigrationOperation> operations, IModel? model, ISqlGenerationHelper sql)
    {
        var marked = operations.Where(IsMarked).Cast<AlterColumnOperation>().ToList();
        if (marked.Count == 0)
        {
            return null;
        }

        var target = model?.GetRelationalModel();
        var text = new StringBuilder("PRAGMA defer_foreign_keys = ON;").AppendLine();
        foreach (var alter in marked)
        {
            // Rask keeps a Guid as lower-case text on SQLite; a plain context keeps EF Core's upper case.
            var lower = target?.FindTable(alter.Table, alter.Schema)?.FindColumn(alter.Name) is not { } column || GuidsInLowerCase.Marks(column);
            var name = sql.DelimitIdentifier(alter.Name);
            var hex = $"printf('%016{(lower ? "x" : "X")}', CAST({name} AS INTEGER))";
            text.Append("UPDATE ").Append(sql.DelimitIdentifier(alter.Table, alter.Schema))
                .Append(" SET ").Append(name).Append(" = '00000000-0000-0000-' || substr(").Append(hex).Append(", 1, 4) || '-' || substr(")
                .Append(hex).Append(", 5) WHERE ").Append(name).AppendLine(" IS NOT NULL;");
        }

        return new SqlOperation { Sql = text.ToString() };
    }

    private static List<MigrationOperation> Block(
        List<AlterColumnOperation> marked, Constraints over, IRelationalModel target, Dialect dialect, bool stored)
    {
        var block = new List<MigrationOperation>();

        // Dropped where the database has them: a key or an index the target names but the database does not have yet is
        // made below all the same, in place of the add EF Core wrote for it.
        block.AddRange(over.ForeignKeys.Select(k => dialect.DropConstraint(k.Table.Name, k.Table.Schema, k.Name)));
        block.AddRange(over.Tenants.Select(t => dialect.DropConstraint(t.Table, t.Schema, t.Reference.Name)));
        block.AddRange(over.Indexes.Select(i => dialect.DropIndex(i.Table.Name, i.Table.Schema, i.Name)));
        block.AddRange(over.Uniques.Select(u => dialect.DropConstraint(u.Table.Name, u.Table.Schema, u.Name)));
        block.AddRange(over.Keys.Select(k => dialect.DropConstraint(k.Table.Name, k.Table.Schema, k.Name)));

        foreach (var alter in marked)
        {
            var type = target.FindTable(alter.Table, alter.Schema)?.FindColumn(alter.Name)?.StoreType ?? alter.ColumnType;
            var moving = alter.Name + Moving;
            block.Add(new AddColumnOperation { Table = alter.Table, Schema = alter.Schema, Name = moving, ClrType = typeof(Guid), ColumnType = type, IsNullable = true });
            block.Add(dialect.Fill(alter.Table, alter.Schema, alter.Name, moving, stored));
            block.Add(new DropColumnOperation { Table = alter.Table, Schema = alter.Schema, Name = alter.Name });
            block.Add(new RenameColumnOperation { Table = alter.Table, Schema = alter.Schema, Name = moving, NewName = alter.Name });
            if (!alter.IsNullable)
            {
                block.Add(dialect.NotNull(alter.Table, alter.Schema, alter.Name, type));
            }
        }

        block.AddRange(over.Keys.Select(AddPrimaryKeyOperation.CreateFrom));
        block.AddRange(over.Uniques.Select(AddUniqueConstraintOperation.CreateFrom));
        block.AddRange(over.Indexes.Select(CreateIndexOperation.CreateFrom));
        block.AddRange(over.ForeignKeys.Select(AddForeignKeyOperation.CreateFrom));
        block.AddRange(over.Tenants.Select(t => t.Reference.On(t.Table, t.Schema, t.Column)));
        return block;
    }

    // An operation that makes a table, a column, a key or an index — which may need a moved column already a Guid (a new
    // table's key to the moved one): the block goes before the first of them, after the drops and renames EF Core puts first.
    private static bool MakesSomething(MigrationOperation operation) =>
        operation is CreateTableOperation or AddColumnOperation or AlterColumnOperation or AddForeignKeyOperation or CreateIndexOperation
            or AddPrimaryKeyOperation or AddUniqueConstraintOperation or InsertDataOperation or UpdateDataOperation;

    private static bool IsInteger(Type? type)
    {
        var clr = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
        return clr == typeof(int) || clr == typeof(long) || clr == typeof(short);
    }

    // A Guid, or an id typed over one (record struct UserId(Guid Value)): a uniqueidentifier or uuid on SQL Server and
    // PostgreSQL, and on SQLite the lower-case text Rask keeps every Guid column in (GuidsInLowerCase), a typed id's too.
    private static bool HoldsGuid(IColumn column) =>
        column.ProviderClrType == typeof(Guid) ||
        GuidsInLowerCase.Marks(column) ||
        (column.PropertyMappings.Count > 0 &&
         column.PropertyMappings.All(static m => (Nullable.GetUnderlyingType(m.Property.ClrType) ?? m.Property.ClrType) == typeof(Guid)));

    private static InvalidOperationException NoModel(AlterColumnOperation alter) =>
        new($"The migration turns {alter.Table}.{alter.Name} from numbers into Guids, which Rask writes from the migration's own "
            + "target model (its .Designer.cs), and there is none. Add the migration with `rask db add` or `dotnet ef migrations add`, "
            + "which writes it.");

    /// <summary>The keys, indexes and foreign keys of the target over a moved column, which the move drops and makes again.</summary>
    private sealed class Constraints
    {
        // SQL Server's INCLUDE columns of an index, which Rask.Data names without a reference to the provider.
        private const string IncludeAnnotation = "SqlServer:Include";

        private readonly HashSet<(string Table, string? Schema, string Name)> _names = [];

        internal List<IForeignKeyConstraint> ForeignKeys { get; } = [];

        internal List<ITableIndex> Indexes { get; } = [];

        // The primary keys and unique constraints: made before the foreign keys that point at them.
        internal List<IPrimaryKeyConstraint> Keys { get; } = [];

        internal List<IUniqueConstraint> Uniques { get; } = [];

        internal List<(string Table, string? Schema, string Column, TenantReference Reference)> Tenants { get; } = [];

        internal static Constraints Over(
            IRelationalModel target, IReadOnlySet<(string Table, string? Schema, string Column)> moved, IReadOnlySet<(string Name, string? Schema)> created)
        {
            var over = new Constraints();
            bool Moved(ITableBase table, IEnumerable<IColumn> columns) => columns.Any(c => moved.Contains((table.Name, table.Schema, c.Name)));

            foreach (var table in target.Tables.Where(t => !t.IsExcludedFromMigrations && !created.Contains((t.Name, t.Schema))))
            {
                foreach (var key in table.ForeignKeyConstraints.Where(k => Moved(table, k.Columns) || Moved(k.PrincipalTable, k.PrincipalColumns)))
                {
                    over.Add(table, key.Name);
                    over.ForeignKeys.Add(key);
                }

                foreach (var index in table.Indexes.Where(i => Moved(table, i.Columns) || Mentions(i, table, moved)))
                {
                    over.Add(table, index.Name);
                    over.Indexes.Add(index);
                }

                if (table.PrimaryKey is { } primary && Moved(table, primary.Columns))
                {
                    over.Add(table, primary.Name);
                    over.Keys.Add(primary);
                }

                foreach (var unique in table.UniqueConstraints.Where(u => !u.GetIsPrimaryKey() && Moved(table, u.Columns)))
                {
                    over.Add(table, unique.Name);
                    over.Uniques.Add(unique);
                }
            }

            foreach (var ((table, schema), (column, reference)) in TenantReference.In(target))
            {
                if (!created.Contains((table, schema)) &&
                    (moved.Contains((table, schema, column)) || moved.Contains((reference.PrincipalTable, reference.PrincipalSchema, reference.PrincipalColumn))))
                {
                    over._names.Add((table, schema, reference.Name));
                    over.Tenants.Add((table, schema, column, reference));
                }
            }

            return over;
        }

        /// <summary>Whether <paramref name="operation" /> is EF Core's add or drop of one of these, which the move does itself.</summary>
        internal bool Replaces(MigrationOperation operation) => operation switch
        {
            AddForeignKeyOperation k => _names.Contains((k.Table, k.Schema, k.Name)),
            DropForeignKeyOperation k => _names.Contains((k.Table, k.Schema, k.Name)),
            CreateIndexOperation i => _names.Contains((i.Table, i.Schema, i.Name)),
            DropIndexOperation i => i.Table is { } table && _names.Contains((table, i.Schema, i.Name)),
            AddPrimaryKeyOperation k => _names.Contains((k.Table, k.Schema, k.Name)),
            DropPrimaryKeyOperation k => _names.Contains((k.Table, k.Schema, k.Name)),
            AddUniqueConstraintOperation u => _names.Contains((u.Table, u.Schema, u.Name)),
            DropUniqueConstraintOperation u => _names.Contains((u.Table, u.Schema, u.Name)),
            _ => false,
        };

        private void Add(ITable table, string name) => _names.Add((table.Name, table.Schema, name));

        // SQL Server: an index whose filter or INCLUDE names the column holds it too, and stops the column's DROP.
        private static bool Mentions(ITableIndex index, ITable table, IReadOnlySet<(string Table, string? Schema, string Column)> moved)
        {
            var included = index.MappedIndexes
                .Select(static i => i.FindAnnotation(IncludeAnnotation)?.Value)
                .Append(index.FindAnnotation(IncludeAnnotation)?.Value)
                .OfType<IEnumerable<string>>()
                .SelectMany(static names => names)
                .ToHashSet(StringComparer.Ordinal);
            return moved.Where(m => string.Equals(m.Table, table.Name, StringComparison.Ordinal) && string.Equals(m.Schema, table.Schema, StringComparison.Ordinal))
                .Any(m => included.Contains(m.Column) ||
                          (index.Filter is { } filter && filter.Contains(m.Column, StringComparison.Ordinal)));
        }
    }

    /// <summary>What SQL Server and PostgreSQL say differently for the move.</summary>
    private sealed class Dialect(string provider, ISqlGenerationHelper sql)
    {
        private bool IsSqlServer => string.Equals(provider, ProviderNames.SqlServer, StringComparison.Ordinal);

        internal SqlOperation DropConstraint(string table, string? schema, string name) => new()
        {
            Sql = IsSqlServer
                ? $"IF EXISTS (SELECT 1 FROM sys.objects WHERE name = {Text(name)} AND parent_object_id = OBJECT_ID({Text(Table(table, schema))}))" +
                  $" ALTER TABLE {Table(table, schema)} DROP CONSTRAINT {sql.DelimitIdentifier(name)};"
                : $"ALTER TABLE {Table(table, schema)} DROP CONSTRAINT IF EXISTS {sql.DelimitIdentifier(name)};",
        };

        internal SqlOperation DropIndex(string table, string? schema, string name) => new()
        {
            Sql = IsSqlServer
                ? $"DROP INDEX IF EXISTS {sql.DelimitIdentifier(name)} ON {Table(table, schema)};"
                : $"DROP INDEX IF EXISTS {sql.DelimitIdentifier(name, schema)};",
        };

        // The number n as TenantNumber.ToGuid(n): eight zero bytes, then n as a big-endian 64-bit integer — in SQL Server's
        // native layout those are its last eight bytes as they are, which the time-ordered layout moves to the front.
        internal SqlOperation Fill(string table, string? schema, string column, string moving, bool stored)
        {
            var number = sql.DelimitIdentifier(column);
            string guid;
            if (IsSqlServer)
            {
                var native = $"CAST(0x0000000000000000 + CAST(CAST({number} AS bigint) AS binary(8)) AS uniqueidentifier)";
                guid = stored ? SqlServerGuidOrder.StoredFromNative(native) : native;
            }
            else
            {
                guid = $"CAST(lpad(to_hex(CAST({number} AS bigint)), 32, '0') AS uuid)";
            }

            return new SqlOperation
            {
                Sql = $"UPDATE {Table(table, schema)} SET {sql.DelimitIdentifier(moving)} = {guid} WHERE {number} IS NOT NULL;",
            };
        }

        internal SqlOperation NotNull(string table, string? schema, string column, string? type) => new()
        {
            Sql = IsSqlServer
                ? $"ALTER TABLE {Table(table, schema)} ALTER COLUMN {sql.DelimitIdentifier(column)} {type ?? "uniqueidentifier"} NOT NULL;"
                : $"ALTER TABLE {Table(table, schema)} ALTER COLUMN {sql.DelimitIdentifier(column)} SET NOT NULL;",
        };

        private string Table(string table, string? schema) => sql.DelimitIdentifier(table, schema);

        private static string Text(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
    }
}
