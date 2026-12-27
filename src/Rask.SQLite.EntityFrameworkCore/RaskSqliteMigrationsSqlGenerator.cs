// EF1001: SqliteMigrationsSqlGenerator is EF-internal, but subclassing the provider's generator is the only
// seam that can add DDL to a migration while keeping every SQLite behaviour the provider implements (notably
// its table-rebuild rewriting). The base type moves with the EF Core version this package already pins, so an
// EF Core major upgrade must re-verify this file — the NoOverlap tests cover exactly that.
#pragma warning disable EF1001

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data;

namespace Rask.SQLite;

/// <summary>
/// Emits the triggers enforcing each exclusive range the model declares, on top of the SQLite
/// provider's own migration SQL. Registered by <c>UseRaskSqlite(...)</c>.
/// </summary>
/// <remarks>
/// The DDL is appended at the <em>end</em> of the migration rather than attached to the <c>CREATE TABLE</c>,
/// and always drops before it creates. That matters because SQLite cannot <c>ALTER</c> most things in place:
/// EF's provider rebuilds the table (create <c>ef_temp_*</c>, copy, <c>DROP TABLE</c>, rename), which takes
/// the old triggers with it. Re-emitting last restores them whichever path the provider took, and the
/// drop-then-create keeps it idempotent.
/// </remarks>
/// <param name="dependencies">Generator dependencies, supplied by EF Core.</param>
/// <param name="migrationsAnnotations">Provider annotations, supplied by EF Core.</param>
public class RaskSqliteMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    IRelationalAnnotationProvider migrationsAnnotations)
    : SqliteMigrationsSqlGenerator(dependencies, migrationsAnnotations), INoOverlapEnforcer, IFullTextSearchEnforcer, IJsonIndexEnforcer
{
    /// <inheritdoc />
    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        _added = operations.OfType<AddColumnOperation>().Where(static a => !a.IsNullable && (a.DefaultValue is not null || a.DefaultValueSql is not null)).ToList();
        var commands = base.Generate(
            NumberedMigration.Written(SqliteMoments.Written(operations, Dependencies.SqlGenerationHelper), Dependencies.CurrentContext.Context),
            model,
            options).ToList();

        // An app's numbers turned into Guids: the table rebuilds above copied them into the text columns as they were.
        if (NumbersToGuids.RewrittenOnSqlite(operations, model, Dependencies.SqlGenerationHelper) is { } numbers)
        {
            commands.AddRange(base.Generate([numbers], model, options));
        }

        commands.AddRange(NoOverlapDdl.Build(operations, model, Dependencies));
        commands.AddRange(FullTextSearchDdl.Build(operations, model, Dependencies));
        commands.AddRange(JsonIndexDdl.Build(operations, model, Dependencies));
        return commands;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     A unique key dropped by name (<c>b.DropUniqueKey(…)</c>): <c>DROP INDEX IF EXISTS</c>. A unique key a
    ///     migration makes on SQLite is always an index; one in a table's own definition goes only with the table.
    /// </remarks>
    protected override void Generate(DropIndexOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(builder);
        // `b.DropUniqueKey(…)` (Rask.Data): the constraint or the index of that name, whichever the table holds.
        if (operation.FindAnnotation("Rask:DropUniqueKey") is null || operation.Table is null)
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var drop = operation;
        var sql = Dependencies.SqlGenerationHelper;
        builder.Append("DROP INDEX IF EXISTS ").Append(sql.DelimitIdentifier(drop.Name)).AppendLine(sql.StatementTerminator);
        if (terminate)
        {
            builder.EndCommand();
        }
    }

    /// <inheritdoc />
    /// <remarks>
    ///     A table the provider rebuilds is created again from EF Core's model (<c>ef_temp_lorries</c>), which does not hold
    ///     the tenant's foreign key Rask writes: it is added back here, so a rebuild never loses it. A table a migration
    ///     creates carries it already (RaskMigrationsModelDiffer), and is left as it is.
    ///     <para>
    ///         Nor does the model hold the default of a required column the same migration adds, which is the migration's own (an
    ///         aggregate's <c>Version</c>, 1): the rebuild would leave the column <c>NOT NULL</c> with none, and the release
    ///         before, still running and writing no such column, could add no row. It is kept, as SQL Server and PostgreSQL
    ///         keep it.
    ///     </para>
    /// </remarks>
    protected override void Generate(
        CreateTableOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var table = operation.Name.StartsWith(RebuiltPrefix, StringComparison.Ordinal) ? operation.Name[RebuiltPrefix.Length..] : operation.Name;
        if (TenantReference.In(model?.GetRelationalModel()).TryGetValue((table, operation.Schema), out var tenant) &&
            !operation.ForeignKeys.Exists(key => string.Equals(key.Name, tenant.Reference.Name, StringComparison.Ordinal)))
        {
            operation.ForeignKeys.Add(tenant.Reference.On(operation.Name, operation.Schema, tenant.Column));
        }

        if (operation.Name.StartsWith(RebuiltPrefix, StringComparison.Ordinal))
        {
            KeepAddedDefaults(operation, table);
        }

        base.Generate(operation, model, builder, terminate);
    }

    private void KeepAddedDefaults(CreateTableOperation rebuilt, string table)
    {
        foreach (var column in rebuilt.Columns.Where(static c => c is { DefaultValue: null, DefaultValueSql: null, ComputedColumnSql: null }))
        {
            var added = _added.Find(a =>
                string.Equals(a.Table, table, StringComparison.Ordinal) && string.Equals(a.Schema, rebuilt.Schema, StringComparison.Ordinal) &&
                string.Equals(a.Name, column.Name, StringComparison.Ordinal));
            (column.DefaultValue, column.DefaultValueSql) = (added?.DefaultValue, added?.DefaultValueSql);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    ///     An index Rask's conventions own on a table already there (<see cref="IfMissing" />) is created
    ///     <c>IF NOT EXISTS</c>, so a migration snapshot that lost one the database kept does not stop on its name.
    /// </remarks>
    protected override void Generate(
        CreateIndexOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(builder);
        if (!IfMissing.IsMarked(operation))
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var sql = Dependencies.SqlGenerationHelper;
        builder
            .Append(operation.IsUnique ? "CREATE UNIQUE INDEX IF NOT EXISTS " : "CREATE INDEX IF NOT EXISTS ")
            .Append(sql.DelimitIdentifier(operation.Name))
            .Append(" ON ")
            .Append(sql.DelimitIdentifier(operation.Table, operation.Schema))
            .Append(" (");
        GenerateIndexColumnList(operation, model, builder);
        builder.Append(")");
        IndexOptions(operation, model, builder);

        if (terminate)
        {
            builder.AppendLine(sql.StatementTerminator);
            EndStatement(builder);
        }
    }

    // The required columns the migration being written adds with a default.
    private List<AddColumnOperation> _added = [];

    // The name EF Core's SQLite provider gives the table it rebuilds into.
    private const string RebuiltPrefix = "ef_temp_";
}
