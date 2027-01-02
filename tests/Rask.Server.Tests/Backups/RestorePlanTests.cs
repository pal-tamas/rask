using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>A restore is planned from the backups' names: the newest whole one at or before the moment, then its logs up to the one holding it.</summary>
public sealed class RestorePlanTests
{
    private static readonly DateTimeOffset Day = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);

    private static BackupName Backup(BackupKind kind, double hours, string database = "shop") =>
        BackupName.At(database, kind, Day.AddHours(hours), null, kind == BackupKind.Log ? "trn" : "bak", gzipped: true);

    private static readonly BackupName[] Week =
    [
        Backup(BackupKind.Full, 2),
        Backup(BackupKind.Log, 2.25),
        Backup(BackupKind.Log, 2.5),
        Backup(BackupKind.Copy, 2.6),
        Backup(BackupKind.Log, 2.75),
        Backup(BackupKind.Full, 26),
        Backup(BackupKind.Log, 26.25),
        Backup(BackupKind.Full, 1, database: "other"),
    ];

    [Fact]
    public void With_no_moment_the_newest_whole_backup_and_every_log_after_it_are_replayed()
    {
        var plan = RestorePlan.For(Week, "shop", at: null, out _);

        Assert.NotNull(plan);
        Assert.Equal(Day.AddHours(26), plan.Base.Taken);
        Assert.Equal([Day.AddHours(26.25)], plan.Logs.Select(static l => l.Taken));
        Assert.Null(plan.StopAt);
    }

    [Fact]
    public void A_moment_between_two_logs_replays_up_to_the_log_that_holds_it_and_stops_there()
    {
        var at = Day.AddHours(2.4);

        var plan = RestorePlan.For(Week, "shop", at, out _);

        Assert.NotNull(plan);
        Assert.Equal(Day.AddHours(2), plan.Base.Taken);
        Assert.Equal([Day.AddHours(2.25), Day.AddHours(2.5)], plan.Logs.Select(static l => l.Taken));
        Assert.Equal(at, plan.StopAt);
        Assert.Equal(at, plan.Reaches);
    }

    [Fact]
    public void A_copy_only_backup_is_a_base_like_a_full_one()
    {
        var plan = RestorePlan.For(Week, "shop", Day.AddHours(2.7), out _);

        Assert.NotNull(plan);
        Assert.Equal(BackupKind.Copy, plan.Base.Kind);
        Assert.Equal([Day.AddHours(2.75)], plan.Logs.Select(static l => l.Taken));
    }

    [Fact]
    public void A_moment_past_the_newest_log_reaches_only_as_far_as_that_log()
    {
        var plan = RestorePlan.For(Week, "shop", Day.AddHours(30), out _);

        Assert.NotNull(plan);
        Assert.Equal(Day.AddHours(26.25), plan.Reaches);
    }

    [Fact]
    public void A_moment_before_every_whole_backup_is_refused_saying_how_far_back_they_go()
    {
        var plan = RestorePlan.For(Week, "shop", Day.AddHours(1), out var why);

        Assert.Null(plan);
        Assert.Contains("the oldest backup is from 2026-12-03 02:00:00Z", why, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_databases_backups_are_never_planned()
    {
        var plan = RestorePlan.For(Week, "missing", at: null, out var why);

        Assert.Null(plan);
        Assert.Equal("There is no backup of missing at the destination.", why);
    }

    [Fact]
    public void Logs_alone_are_no_plan()
    {
        var plan = RestorePlan.For([Backup(BackupKind.Log, 3)], "shop", at: null, out var why);

        Assert.Null(plan);
        Assert.Contains("only log backups", why, StringComparison.Ordinal);
    }
}
