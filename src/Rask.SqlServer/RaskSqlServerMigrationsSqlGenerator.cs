using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;
using Rask.Data;

namespace Rask.SqlServer;

/// <summary>
///     SQL Server's migrations, with the rewrite of a column of moments from the app's wall clock to UTC
///     (<see cref="MomentsInUtc" />) written out as the <c>UPDATE</c> it is, in the zone fixed into the migration as it was added.
/// </summary>
/// <remarks>
///     <c>AT TIME ZONE</c> reads a wall time the clock showed twice as its first occurrence and moves one it skipped
///     forward — the rule a <c>Moment</c> follows — so the rows say what the app would have stored. The zone is SQL
///     Server's name for it (<c>Central Europe Standard Time</c> for <c>Europe/Budapest</c>), which SQL Server on Linux
///     reads too. It is asked once a day of the column rather than once a row (<see cref="SqlServerMomentRewrite" />), with
///     the same rows as the result. A migration added in UTC had the wall clock in UTC already, and nothing is rewritten.
///     <para>
///         A database Rask creates — <c>EnsureCreated</c>, the first <c>Migrate</c> — is created in the app's language's
///         collation (<c>Hungarian_100_CI_AS_SC</c>) unless the model names one, so its text compares and orders in the
///         language with nothing written into the queries. A database made before is never altered.
///     </para>
/// </remarks>
internal sealed class RaskSqlServerMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    ICommandBatchPreparer commandBatchPreparer,
    SqlServerTextOrder textOrder)
    : SqlServerMigrationsSqlGenerator(dependencies, commandBatchPreparer)
{
    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default) =>
        base.Generate(
            NumberedMigration.Written(
                MomentsInUtc.Written(NumbersToGuids.Moved(operations, model, ProviderNames.SqlServer, Dependencies.SqlGenerationHelper), Rewrite),
                Dependencies.CurrentContext.Context),
            model,
            options);

    protected override void Generate(SqlServerCreateDatabaseOperation operation, IModel? model, MigrationCommandListBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(operation);
        operation.Collation ??= textOrder.Collation;
        base.Generate(operation, model, builder);
    }

    /// <summary>
    ///     A key Rask's conventions own (<see cref="IfMissing" />) is added only when the table has none of its name, and a
    ///     <c>PRINT</c> says so when it has.
    /// </summary>
    protected override void Generate(AddForeignKeyOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate = true)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(builder);
        if (!IfMissing.IsMarked(operation))
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var sql = Dependencies.SqlGenerationHelper;
        builder.Append("IF OBJECT_ID(").Append(Text(sql.DelimitIdentifier(operation.Name, operation.Schema))).AppendLine(", N'F') IS NULL");
        builder.AppendLine("BEGIN");
        using (builder.Indent())
        {
            base.Generate(operation, model, builder, terminate: false);
            builder.AppendLine(sql.StatementTerminator);
        }

        Kept(builder, IfMissing.Kept("foreign key", operation.Name, operation.Table, operation.Schema), terminate);
    }

    /// <summary>
    ///     An index Rask's conventions own (<see cref="IfMissing" />) is created only when its table has none of its name,
    ///     and a <c>PRINT</c> says so when it has.
    /// </summary>
    protected override void Generate(CreateIndexOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate = true)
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
            .Append("IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = ").Append(Text(operation.Name))
            .Append(" AND object_id = OBJECT_ID(").Append(Text(sql.DelimitIdentifier(operation.Table, operation.Schema))).AppendLine("))");
        builder.AppendLine("BEGIN");
        using (builder.Indent())
        {
            base.Generate(operation, model, builder, terminate: false);
            builder.AppendLine(sql.StatementTerminator);
        }

        Kept(builder, IfMissing.Kept("index", operation.Name, operation.Table, operation.Schema), terminate);
    }

    /// <summary>A unique key dropped by name: the constraint when the table holds one, else the index, else nothing.</summary>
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
        var table = sql.DelimitIdentifier(drop.Table, drop.Schema);
        builder
            .Append("IF OBJECT_ID(").Append(Text(sql.DelimitIdentifier(drop.Name, drop.Schema))).AppendLine(", N'UQ') IS NOT NULL")
            .Append("    ALTER TABLE ").Append(table).Append(" DROP CONSTRAINT ").Append(sql.DelimitIdentifier(drop.Name)).AppendLine(sql.StatementTerminator)
            .Append("ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = ").Append(Text(drop.Name))
            .Append(" AND object_id = OBJECT_ID(").Append(Text(table)).AppendLine("))")
            .Append("    DROP INDEX ").Append(sql.DelimitIdentifier(drop.Name)).Append(" ON ").Append(table).AppendLine(sql.StatementTerminator);
        if (terminate)
        {
            builder.EndCommand();
        }
    }

    // The end of the guarded add, and the ELSE: the note that the database had the object already.
    private void Kept(MigrationCommandListBuilder builder, string kept, bool terminate)
    {
        builder.AppendLine("END").AppendLine("ELSE");
        using (builder.Indent())
        {
            builder.Append("PRINT ").Append(Text(kept));
        }

        if (terminate)
        {
            builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
            EndStatement(builder);
        }
    }

    private string Text(string value) => Dependencies.TypeMappingSource.GetMapping(typeof(string)).GenerateSqlLiteral(value);

    private string? Rewrite(string table, string? schema, string column, TimeZoneInfo zone)
    {
        if (SqlServerZone.IsUtc(zone))
        {
            return null;
        }

        var sql = Dependencies.SqlGenerationHelper;
        return SqlServerMomentRewrite.Batch(sql.DelimitIdentifier(table, schema), sql.DelimitIdentifier(column), SqlServerZone.Of(zone), sql.StatementTerminator);
    }
}
