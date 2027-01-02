using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     The two migrations as <c>migrations script</c> writes them, and the script run as a client of the database runs one:
///     batch by batch on one connection, going on after a batch that failed.
/// </summary>
internal static partial class OverlapScripts
{
    /// <summary>The id of the first migration, which retires.</summary>
    public const string Expand = "20261227000001_OverlapExpand";

    /// <summary>The id of the second, which drops.</summary>
    public const string Contract = "20261227000002_OverlapContract";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The steps the migrations below stand for in the calling flow: each provider scaffolds its own.</summary>
    internal static AsyncLocal<(OverlapStep Expand, OverlapStep Contract)> Steps { get; } = new();

    /// <summary>Writes the script and runs it, in a session of its own.</summary>
    /// <returns>The first error the database answered with, or null.</returns>
    public static async Task<Exception?> RunAsync(
        Func<DbContext> open, (OverlapStep Expand, OverlapStep Contract) steps, string? from, string to, bool idempotent)
    {
        Steps.Value = steps;
        await using var context = open();
        var script = context.GetService<IMigrator>().GenerateScript(
            from, to, idempotent ? MigrationsSqlGenerationOptions.Idempotent : MigrationsSqlGenerationOptions.Default);
        await context.Database.OpenConnectionAsync(Ct);
        Exception? failed = null;
        foreach (var batch in context.Database.IsSqlServer() ? Go().Split(script) : [script])
        {
            if (string.IsNullOrWhiteSpace(batch))
            {
                continue;
            }

            try
            {
                await using var command = context.Database.GetDbConnection().CreateCommand();
                command.CommandText = batch;
                await command.ExecuteNonQueryAsync(Ct);
            }
            catch (DbException refused)
            {
                failed ??= refused;
            }
        }

        if (context.Database.GetDbConnection() is SqliteConnection sqlite)
        {
            // The session ends with the script: what it left open, and its temporary tables, with it.
            SqliteConnection.ClearPool(sqlite);
        }

        return failed;
    }

    /// <summary>Takes the two migrations out of the database's history, which a server's tests share.</summary>
    public static async Task ForgetAsync(Func<DbContext> open)
    {
        await using var context = open();
        var history = context.GetService<IHistoryRepository>();
        if (await history.ExistsAsync(Ct))
        {
            await context.Database.ExecuteSqlRawAsync(history.GetDeleteScript(Expand), Ct);
            await context.Database.ExecuteSqlRawAsync(history.GetDeleteScript(Contract), Ct);
        }
    }

    [GeneratedRegex(@"^GO\s*$", RegexOptions.Multiline, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Go();
}

/// <summary>The first migration: what <see cref="OverlapSteps" /> scaffolded in the calling flow.</summary>
[DbContext(typeof(OverlapNowContext))]
[Migration(OverlapScripts.Expand)]
public sealed class OverlapExpandMigration : Migration
{
    /// <inheritdoc />
    public override IModel TargetModel => OverlapScripts.Steps.Value.Expand.Model;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Operations.AddRange(OverlapScripts.Steps.Value.Expand.Up);
}

/// <summary>The second migration.</summary>
[DbContext(typeof(OverlapNowContext))]
[Migration(OverlapScripts.Contract)]
public sealed class OverlapContractMigration : Migration
{
    /// <inheritdoc />
    public override IModel TargetModel => OverlapScripts.Steps.Value.Contract.Model;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Operations.AddRange(OverlapScripts.Steps.Value.Contract.Up);
}
