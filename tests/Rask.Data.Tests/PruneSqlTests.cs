using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data.Tests;

/// <summary>
///     The statement one batch of a <c>b.Prune(…)</c> sends, checked as SQL, offline: a <c>DELETE</c> of the first rows the
///     predicate matches by key, on every provider — no connection is opened, and the statement is caught before it is sent.
/// </summary>
public sealed class PruneSqlTests
{
    private static readonly DateTime Cutoff = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task On_SQL_Server_a_batch_deletes_the_first_matching_rows_by_key()
    {
        var sql = await DeleteSent(o => o.UseSqlServer("Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true"));

        Assert.Equal(
            """
            SET NOCOUNT OFF;
            DELETE FROM [s]
            FROM [Stubs] AS [s]
            WHERE [s].[Id] IN (
                SELECT TOP(@p) [s0].[Id]
                FROM [Stubs] AS [s0]
                WHERE [s0].[ExpiresAt] < @cutoff
                ORDER BY [s0].[Id]
            )
            """,
            sql);
    }

    [Fact]
    public async Task On_PostgreSQL_a_batch_deletes_the_first_matching_rows_by_key()
    {
        var sql = await DeleteSent(o => o.UseNpgsql("Host=localhost;Database=rask;Username=rask;Password=x"));

        Assert.Equal(
            """
            DELETE FROM "Stubs" AS s
            WHERE s."Id" IN (
                SELECT s0."Id"
                FROM "Stubs" AS s0
                WHERE s0."ExpiresAt" < @cutoff
                ORDER BY s0."Id"
                LIMIT @p
            )
            """,
            sql);
    }

    [Fact]
    public async Task On_SQLite_a_batch_deletes_the_first_matching_rows_by_key()
    {
        var sql = await DeleteSent(o => o.UseSqlite("Data Source=:memory:"));

        Assert.Equal(
            """
            DELETE FROM "Stubs" AS "s"
            WHERE "s"."Id" IN (
                SELECT "s0"."Id"
                FROM "Stubs" AS "s0"
                WHERE "s0"."ExpiresAt" < @cutoff
                ORDER BY "s0"."Id"
                LIMIT @p
            )
            """,
            sql);
    }

    private static async Task<string> DeleteSent(Func<DbContextOptionsBuilder<StubContext>, DbContextOptionsBuilder<StubContext>> provider)
    {
        var caught = new CaughtDelete();
        await using var db = new StubContext(provider(OptionsLayout.LikeAddDbContext<StubContext>()).AddInterceptors(caught).Options);

        var cutoff = Cutoff;
        await BulkPrune.Rows<Stub>(db, s => s.ExpiresAt < cutoff, 500).ExecuteDeleteAsync(Ct);

        return (caught.Sql ?? throw new InvalidOperationException("No DELETE was sent.")).ReplaceLineEndings("\n").TrimEnd();
    }

    public sealed class Stub
    {
        public int Id { get; set; }

        public DateTime ExpiresAt { get; set; }
    }

    private sealed class StubContext(DbContextOptions<StubContext> options) : DbContext(options)
    {
        public DbSet<Stub> Stubs => Set<Stub>();
    }

    // Opens nothing and sends nothing: the statement is kept, and answered as if it had deleted no row.
    private sealed class CaughtDelete : DbCommandInterceptor, IDbConnectionInterceptor
    {
        public string? Sql { get; private set; }

        public ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult.Suppress());

        public ValueTask<InterceptionResult> ConnectionClosingAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            ValueTask.FromResult(InterceptionResult.Suppress());

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Sql = command.CommandText;
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
    }
}
