using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A read cancelled while the server works on it ends in a cancellation on every provider, never in the driver's own
///     failure: SqlClient says one as a <c>SqlException</c>, which was a fault to whoever caught it.
/// </summary>
/// <remarks>The statement takes a minute, so whenever the cancellation comes it is the read's end.</remarks>
internal static class CancelledRead
{
    internal static async Task IsACancellation(DbContext db, FormattableString minuteLong)
    {
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await db.Database.OpenConnectionAsync(leaving.Token);
        var reading = db.Database.SqlQuery<int>(minuteLong).ToListAsync(leaving.Token);
        leaving.CancelAfter(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }
}

/// <summary><see cref="CancelledRead" /> on SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerCancelledReadTests
{
    [Fact]
    public async Task A_read_cancelled_on_the_server_is_a_cancellation()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        await using var db = ProviderLeg.SqlServer("master").Open<Reads>(static options => new Reads(options));

        await CancelledRead.IsACancellation(db, $"WAITFOR DELAY '00:01:00'; SELECT 1 AS Value");
    }

    private sealed class Reads(DbContextOptions<Reads> options) : DbContext(options);
}

/// <summary><see cref="CancelledRead" /> on PostgreSQL.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresCancelledReadTests
{
    [Fact]
    public async Task A_read_cancelled_on_the_server_is_a_cancellation()
    {
        Assert.SkipUnless(Postgres.Available, Postgres.SkipReason);
        await using var db = ProviderLeg.Postgres("public").Open<Reads>(static options => new Reads(options));

        await CancelledRead.IsACancellation(db, $"SELECT 1 AS \"Value\" FROM pg_sleep(60)");
    }

    private sealed class Reads(DbContextOptions<Reads> options) : DbContext(options);
}
