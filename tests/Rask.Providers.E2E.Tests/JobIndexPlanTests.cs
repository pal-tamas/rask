using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Rask.Providers.E2E.Tests;

public sealed class SqliteJobsContext(DbContextOptions<SqliteJobsContext> options) : DbContext(options)
{
    // The conventions write the index filters (Where) as the provider's SQL, as an app's context does.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskJobs();
}

/// <summary>
/// The Job table's indexes hold the OPEN jobs (or the noticed ones) alone, so ending a job leaves them instead of
/// rewriting them — and every query that rides one still does. Through <c>UseRaskSqlite</c>, which writes the partial
/// index filters (plain <c>UseSqlite</c> leaves them out); SQL Server's filters are asserted in <c>SqlServerTests</c>.
/// </summary>
public sealed class JobIndexPlanTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"rask-job-index-{Guid.NewGuid():N}.db");
    private ServiceProvider _provider;

    public async ValueTask InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskEvents();
        services.AddRaskJobs<SqliteJobsContext>(o => o.PollInterval = TimeSpan.FromMilliseconds(20));
        services.AddDbContextFactory<SqliteJobsContext>(o => ((DbContextOptionsBuilder<SqliteJobsContext>)o).UseRaskSqliteAt($"Data Source={_file}"));
        _provider = services.BuildServiceProvider();
        await using var db = await _provider.GetRequiredService<IDbContextFactory<SqliteJobsContext>>().CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(_file);
    }

    [Fact]
    public async Task The_claim_the_lane_check_and_retention_ride_their_indexes_with_jobs_ended_and_waiting()
    {
        var queue = _provider.GetRequiredService<IJobs>();
        await queue.Enqueue(new ProbeJob("done"), TestContext.Current.CancellationToken);
        var processor = _provider.GetServices<IHostedService>().OfType<JobProcessor<SqliteJobsContext>>().Single();
        await processor.StartAsync(CancellationToken.None);
        try
        {
            await WaitAsync(async () => await ScalarAsync("SELECT COUNT(*) FROM jobs WHERE processed_at IS NOT NULL") == 1);
        }
        finally
        {
            await processor.StopAsync(CancellationToken.None);
        }
        await queue.Enqueue(new ProbeJob("waits"), TestContext.Current.CancellationToken).InLane("stand-1");

        var claim = await PlanAsync(
            "SELECT id FROM jobs WHERE processed_at IS NULL AND attempts < 5 AND run_at <= '2999-01-01 00:00:00' " +
            "AND (claimed_until IS NULL OR claimed_until <= '2999-01-01 00:00:00') ORDER BY run_at, id LIMIT 10");
        var lane = await PlanAsync("SELECT id FROM jobs WHERE lane = 'stand-1' AND processed_at IS NULL AND claimed_until > '2000-01-01 00:00:00'");
        var runAtIndex = await IndexNamedAsync("ix_jobs_run_at");
        var endedIndex = await IndexNamedAsync("ix_jobs_processed_at");
        var openHeld = await ScalarAsync($"SELECT COUNT(*) FROM jobs INDEXED BY {runAtIndex} WHERE processed_at IS NULL");
        // Retention's read: INDEXED BY fails the statement if the partial index cannot serve it.
        var retention = await ScalarAsync($"SELECT COUNT(*) FROM jobs INDEXED BY {endedIndex} WHERE processed_at IS NOT NULL AND processed_at < '2000-01-01 00:00:00'");
        var userIndex = await IndexNamedAsync("ix_jobs_user_id_processed_at");
        var tenantIndex = await IndexNamedAsync("ix_jobs_tenant_id_processed_at");
        // The bell's read: INDEXED BY fails the statement if the partial index cannot serve it.
        var bell = await ScalarAsync($"SELECT COUNT(*) FROM jobs INDEXED BY {userIndex} WHERE notice IS NOT NULL AND user_id = 'x' AND processed_at >= '2000-01-01 00:00:00'");
        var shared = await ScalarAsync($"SELECT COUNT(*) FROM jobs INDEXED BY {tenantIndex} WHERE notice IS NOT NULL AND tenant_id = 'x' AND processed_at >= '2000-01-01 00:00:00'");
        var endedHeld = await ScalarAsync($"SELECT COUNT(*) FROM jobs INDEXED BY {endedIndex} WHERE processed_at IS NOT NULL");

        Assert.Contains(runAtIndex, claim, StringComparison.Ordinal);
        Assert.Contains("ix_jobs_lane", lane, StringComparison.Ordinal);
        Assert.Equal(0, retention);
        Assert.Equal(0, bell);
        Assert.Equal(0, shared);
        Assert.Equal(1, openHeld);
        Assert.Equal(1, endedHeld);
    }

    // The index Rask's naming gave the columns: the table's own prefix, whatever suffix the pattern adds.
    private async Task<string> IndexNamedAsync(string prefix)
    {
        await using var db = await _provider.GetRequiredService<IDbContextFactory<SqliteJobsContext>>().CreateDbContextAsync();
        await db.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = 'jobs' AND name LIKE $prefix";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "$prefix";
        parameter.Value = prefix + "%";
        command.Parameters.Add(parameter);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var names = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return Assert.Single(names);
    }

    private static async Task WaitAsync(Func<Task<bool>> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!await until())
        {
            Assert.True(DateTime.UtcNow < deadline, "the job never ended");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private async Task<string> PlanAsync(string sql)
    {
        await using var db = await _provider.GetRequiredService<IDbContextFactory<SqliteJobsContext>>().CreateDbContextAsync();
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var plan = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            plan.Add(reader.GetString(3));
        }

        return string.Join(" | ", plan);
    }

    private async Task<long> ScalarAsync(string sql)
    {
        await using var db = await _provider.GetRequiredService<IDbContextFactory<SqliteJobsContext>>().CreateDbContextAsync();
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }
}
