using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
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
///     reads too. A migration added in UTC had the wall clock in UTC already, and nothing is rewritten.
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
        base.Generate(MomentsInUtc.Written(operations, Rewrite), model, options);

    protected override void Generate(SqlServerCreateDatabaseOperation operation, IModel? model, MigrationCommandListBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(operation);
        operation.Collation ??= textOrder.Collation;
        base.Generate(operation, model, builder);
    }

    private string? Rewrite(string table, string? schema, string column, TimeZoneInfo zone)
    {
        if (SqlServerZone.IsUtc(zone))
        {
            return null;
        }

        var name = SqlServerZone.Of(zone);
        var sql = Dependencies.SqlGenerationHelper;
        var quoted = sql.DelimitIdentifier(column);
        return $"UPDATE {sql.DelimitIdentifier(table, schema)} SET {quoted} = CAST(({quoted} AT TIME ZONE N'{name.Replace("'", "''", StringComparison.Ordinal)}') "
               + $"AT TIME ZONE 'UTC' AS datetime2) WHERE {quoted} IS NOT NULL{sql.StatementTerminator}";
    }
}
