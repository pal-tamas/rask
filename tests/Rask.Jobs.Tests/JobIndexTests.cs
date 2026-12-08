using Microsoft.EntityFrameworkCore;

namespace Rask.Jobs.Tests;

/// <summary>
/// The Job table's indexes are over the OPEN jobs (or the noticed ones), so ending a job leaves them instead of
/// rewriting them — and every query that rides one still does: the plan names the index.
/// </summary>
public sealed class JobIndexTests
{
    [Fact]
    public async Task The_claim_scan_and_the_lane_lookup_ride_the_open_job_indexes_after_jobs_ended()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("a"), TestContext.Current.CancellationToken);
        await h.Queue.Enqueue(new RecordJob("b"), TestContext.Current.CancellationToken).InLane("pump-1");
        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.RunUntilAsync(() => h.Recorder.Values.Count == 2);
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }
        await h.Queue.Enqueue(new RecordJob("c"), TestContext.Current.CancellationToken).InLane("pump-1");

        var claim = await PlanAsync(
            h,
            "SELECT Id FROM Job WHERE ProcessedAt IS NULL AND Attempts < 5 AND RunAt <= '2999-01-01 00:00:00' " +
            "AND (ClaimedUntil IS NULL OR ClaimedUntil <= '2999-01-01 00:00:00') ORDER BY RunAt, Id LIMIT 10");
        var lane = await PlanAsync(h, "SELECT Id FROM Job WHERE Lane = 'pump-1' AND ProcessedAt IS NULL AND ClaimedUntil > '2000-01-01 00:00:00'");
        var retention = await PlanAsync(h, "SELECT Id FROM Job WHERE ProcessedAt IS NOT NULL AND ProcessedAt < '2000-01-01 00:00:00'");
        var bell = await PlanAsync(h, "SELECT Id FROM Job WHERE Notice IS NOT NULL AND UserId = 'x' AND (ProcessedAt IS NULL OR ProcessedAt >= '2000-01-01 00:00:00')");

        Assert.Contains("IX_Job_RunAt_Id", claim, StringComparison.Ordinal);
        Assert.Contains("IX_Job_Lane", lane, StringComparison.Ordinal);
        Assert.Contains("IX_Job_ProcessedAt", retention, StringComparison.Ordinal);
        Assert.DoesNotContain("SCAN Job", bell, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ended_job_is_in_the_retention_index_and_a_waiting_one_in_the_open_index_alone()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("a"), TestContext.Current.CancellationToken);
        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.RunUntilAsync(() => h.Recorder.Values.Count == 1);
            await h.WaitUntilAsync(async () => (await h.SingleJobAsync()).ProcessedAt is not null);
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        await h.Queue.Enqueue(new RecordJob("b"), TestContext.Current.CancellationToken);

        var open = await CountAsync(h, "IX_Job_RunAt_Id", "ProcessedAt IS NULL");
        var ended = await CountAsync(h, "IX_Job_ProcessedAt", "ProcessedAt IS NOT NULL");

        Assert.Equal(1, open);
        Assert.Equal(1, ended);
    }

    private static async Task<string> PlanAsync(JobsHarness h, string sql)
    {
        await using var db = h.NewContext();
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);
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

    // Rows the index holds: SQLite answers from the index alone when it is named, so a row outside its filter is not counted.
    private static async Task<long> CountAsync(JobsHarness h, string index, string filter)
    {
        await using var db = h.NewContext();
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM Job INDEXED BY {index} WHERE {filter}";
        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }
}
