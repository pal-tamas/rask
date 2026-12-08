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
        services.AddRaskCqrs();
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
            await WaitAsync(async () => await ScalarAsync("SELECT COUNT(*) FROM Job WHERE ProcessedAt IS NOT NULL") == 1);
        }
        finally
        {
            await processor.StopAsync(CancellationToken.None);
        }
        await queue.Enqueue(new ProbeJob("waits"), TestContext.Current.CancellationToken).InLane("pump-1");

        var claim = await PlanAsync(
            "SELECT Id FROM Job WHERE ProcessedAt IS NULL AND Attempts < 5 AND RunAt <= '2999-01-01 00:00:00' " +
            "AND (ClaimedUntil IS NULL OR ClaimedUntil <= '2999-01-01 00:00:00') ORDER BY RunAt, Id LIMIT 10");
        var lane = await PlanAsync("SELECT Id FROM Job WHERE Lane = 'pump-1' AND ProcessedAt IS NULL AND ClaimedUntil > '2000-01-01 00:00:00'");
        var retention = await PlanAsync("SELECT Id FROM Job WHERE ProcessedAt IS NOT NULL AND ProcessedAt < '2000-01-01 00:00:00'");
        var bell = await PlanAsync("SELECT Id FROM Job WHERE Notice IS NOT NULL AND UserId = 'x' AND ProcessedAt >= '2000-01-01 00:00:00'");
        var openHeld = await ScalarAsync("SELECT COUNT(*) FROM Job INDEXED BY IX_Job_RunAt_Id WHERE ProcessedAt IS NULL");
        var endedHeld = await ScalarAsync("SELECT COUNT(*) FROM Job INDEXED BY IX_Job_ProcessedAt WHERE ProcessedAt IS NOT NULL");

        Assert.Contains("IX_Job_RunAt_Id", claim, StringComparison.Ordinal);
        Assert.Contains("IX_Job_Lane", lane, StringComparison.Ordinal);
        Assert.Contains("IX_Job_ProcessedAt", retention, StringComparison.Ordinal);
        Assert.DoesNotContain("SCAN", bell, StringComparison.Ordinal);
        Assert.Equal(1, openHeld);
        Assert.Equal(1, endedHeld);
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
