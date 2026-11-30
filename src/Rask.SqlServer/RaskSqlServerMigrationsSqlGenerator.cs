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
///     reads too. It is asked once a day of the column rather than once a row (<see cref="SqlServerMomentRewrite" />), with
///     the same rows as the result. A migration added in UTC had the wall clock in UTC already, and nothing is rewritten.
/// </remarks>
internal sealed class RaskSqlServerMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    ICommandBatchPreparer commandBatchPreparer)
    : SqlServerMigrationsSqlGenerator(dependencies, commandBatchPreparer)
{
    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default) =>
        base.Generate(MomentsInUtc.Written(operations, Rewrite), model, options);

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
