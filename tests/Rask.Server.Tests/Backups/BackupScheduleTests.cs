using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>What the schedule takes when: a whole backup first and every FullEvery, the log every LogEvery in between.</summary>
public sealed class BackupScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static readonly DatabaseBackupOptions Options = new();

    [Fact]
    public void A_database_never_backed_up_gets_a_whole_backup_first()
    {
        var due = DatabaseBackupService.Due(new BackupState(), Now, Options);

        Assert.Equal(BackupKind.Full, due);
    }

    [Fact]
    public void The_log_is_due_fifteen_minutes_after_the_last_backup_of_either_kind()
    {
        var state = new BackupState { Full = Now.AddHours(-3), Log = Now.AddMinutes(-15) };

        var due = DatabaseBackupService.Due(state, Now, Options);

        Assert.Equal(BackupKind.Log, due);
    }

    [Fact]
    public void Nothing_is_due_inside_the_log_interval()
    {
        var state = new BackupState { Full = Now.AddHours(-3), Log = Now.AddMinutes(-14) };

        var due = DatabaseBackupService.Due(state, Now, Options);

        Assert.Null(due);
    }

    [Fact]
    public void A_whole_backup_is_due_a_day_after_the_last_one_whatever_the_log_did()
    {
        var state = new BackupState { Full = Now.AddDays(-1), Log = Now.AddMinutes(-1) };

        var due = DatabaseBackupService.Due(state, Now, Options);

        Assert.Equal(BackupKind.Full, due);
    }

    [Fact]
    public void A_verification_is_due_only_when_scheduled_and_the_app_holds_the_read_sas()
    {
        var weekly = new DatabaseBackupOptions { VerifyEvery = TimeSpan.FromDays(7) };
        var withSas = new DatabaseBackupOptions { VerifyEvery = TimeSpan.FromDays(7), ReadSas = "sp=rl&sig=x" };
        var state = new BackupState { Verified = Now.AddDays(-8) };

        Assert.False(DatabaseBackupService.VerifyDue(state, Now, Options));
        Assert.False(DatabaseBackupService.VerifyDue(state, Now, weekly));
        Assert.True(DatabaseBackupService.VerifyDue(state, Now, withSas));
        Assert.False(DatabaseBackupService.VerifyDue(new BackupState { Verified = Now.AddDays(-6) }, Now, withSas));
    }

    [Fact]
    public void Settings_that_cannot_run_say_which_key_is_wrong()
    {
        var options = new DatabaseBackupOptions { LogEvery = TimeSpan.FromDays(2), Retention = TimeSpan.FromHours(1) };

        var problems = options.Problems().ToList();

        Assert.Contains("Rask:Backups:LogEvery must be positive and no longer than FullEvery.", problems);
        Assert.Contains("Rask:Backups:Retention must keep at least one whole backup (FullEvery or longer).", problems);
    }

    [Fact]
    public void The_schedule_runs_only_once_a_destination_is_set()
    {
        Assert.False(new DatabaseBackupOptions().Scheduled);
        Assert.True(new DatabaseBackupOptions { Destination = "/mnt/backups" }.Scheduled);
    }
}
