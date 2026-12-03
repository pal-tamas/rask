using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>
/// Reading backups back, the same for every provider: a restore plans from the names, downloads the chain, restores it
/// beside the database, checks it, and swaps it in keeping the replaced one — or drops it when the check fails; a
/// verification restores, checks and drops; and the app's own commands and schedule drive them.
/// </summary>
public sealed class BackupRestorerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rask-restorer-" + Guid.NewGuid().ToString("N"));

    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 12, 3, 2, 30, 0, TimeSpan.Zero));

    private string Staging => Path.Combine(_root, "staging");

    private string Offsite => Path.Combine(_root, "offsite");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task A_restore_replays_the_chain_beside_the_database_checks_it_and_swaps_it_in_keeping_the_old_one()
    {
        var (backups, runner, restorer) = Create();
        await TakeFullThenLog(runner);
        var said = new List<string>();

        var (plan, _) = await restorer.Plan(at: null, TestContext.Current.CancellationToken);
        var (check, keptAs) = await restorer.Restore(plan!, said.Add, TestContext.Current.CancellationToken);

        Assert.True(check.Whole);
        Assert.Equal("shop_before_20261203024500", keptAs);
        var restored = Assert.Single(backups.Restored);
        Assert.Equal("shop_restore_20261203024500", restored.Target);
        Assert.Equal(["pages of Full", "pages of Log"], restored.Contents);
        Assert.Equal(("shop_restore_20261203024500", "shop_before_20261203024500"), backups.Swapped);
        Assert.Null(BackupState.Read(new BackupStaging(Staging, Staging), "shop").Full);
        Assert.Empty(Directory.EnumerateFiles(Staging, "shop_*"));
        Assert.Contains(said, static line => line.StartsWith("Restoring shop_full_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_restored_database_that_fails_its_check_is_dropped_and_nothing_is_swapped()
    {
        var (backups, runner, restorer) = Create();
        await TakeFullThenLog(runner);
        backups.Broken = true;

        var (plan, _) = await restorer.Plan(at: null, TestContext.Current.CancellationToken);
        var (check, keptAs) = await restorer.Restore(plan!, _ => { }, TestContext.Current.CancellationToken);

        Assert.False(check.Whole);
        Assert.Null(keptAs);
        Assert.Null(backups.Swapped);
        Assert.Equal(["shop_restore_20261203024500"], backups.Dropped);
    }

    [Fact]
    public async Task A_restore_that_fails_half_way_drops_what_it_restored()
    {
        var (backups, runner, restorer) = Create();
        await TakeFullThenLog(runner);
        backups.FailRestore = true;

        var (plan, _) = await restorer.Plan(at: null, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restorer.Restore(plan!, _ => { }, TestContext.Current.CancellationToken));

        Assert.Equal(["shop_restore_20261203024500"], backups.Dropped);
        Assert.Empty(Directory.EnumerateFiles(Staging, "shop_*"));
    }

    [Fact]
    public async Task A_verification_restores_the_newest_checks_it_drops_it_and_remembers_when()
    {
        var (backups, runner, restorer) = Create();
        await TakeFullThenLog(runner);

        var check = await restorer.Verify(_ => { }, TestContext.Current.CancellationToken);

        Assert.True(check.Whole);
        Assert.Equal("shop_verify_20261203024500", Assert.Single(backups.Restored).Target);
        Assert.Contains("shop_verify_20261203024500", backups.Dropped);
        Assert.Null(backups.Swapped);
        Assert.Equal(_clock.GetUtcNow(), BackupState.Read(new BackupStaging(Staging, Staging), "shop").Verified);
    }

    [Fact]
    public async Task A_verification_with_nothing_to_restore_says_so_as_its_problem()
    {
        var (_, _, restorer) = Create();

        var check = await restorer.Verify(_ => { }, TestContext.Current.CancellationToken);

        Assert.Equal(["There is no backup of shop at the destination."], check.Problems);
    }

    [Fact]
    public async Task Reading_back_without_a_destination_says_which_key_to_set()
    {
        var (_, _, restorer) = Create(destination: false);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => restorer.List(TestContext.Current.CancellationToken));

        Assert.Contains("Rask:Backups:Destination", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rehearsal_copy_is_named_for_its_purpose_and_dropped_by_name()
    {
        var (backups, _, restorer) = Create();

        var copy = await restorer.Copy(TestContext.Current.CancellationToken);
        await restorer.Drop(copy, TestContext.Current.CancellationToken);

        Assert.Equal("shop_rehearsal_20261203023000", copy);
        Assert.Equal([copy], backups.Copies);
        Assert.Equal([copy], backups.Dropped);
    }

    [Fact]
    public async Task The_commands_take_list_restore_verify_copy_and_drop()
    {
        var (backups, runner, restorer) = Create();
        await TakeFullThenLog(runner);
        using var services = new ServiceCollection().AddSingleton(runner).AddSingleton(restorer).BuildServiceProvider();

        var (backedUp, backupOut, _) = await Command(services, "db", "backup", "--label", "pre-deploy");
        var (listed, listOut, _) = await Command(services, "db", "backups");
        var (planned, planOut, _) = await Command(services, "db", "restore", "--dry-run");
        var (restoredExit, restoreOut, _) = await Command(services, "db", "restore", "--at", "2026-12-03T02:40:00Z");
        var (verified, verifyOut, _) = await Command(services, "db", "verify-backup");
        var (copied, copyOut, _) = await Command(services, "db", "copy");
        var (dropped, dropOut, _) = await Command(services, "db", "drop-copy", copyOut.Trim());

        Assert.Equal([0, 0, 0, 0, 0, 0, 0], new[] { backedUp, listed, planned, restoredExit, verified, copied, dropped });
        Assert.Contains("_copy_20261203T024500Z_pre-deploy.bak.gz.", backupOut, StringComparison.Ordinal);
        Assert.Equal(3, listOut.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("Restore to 2026-12-03 02:45:00Z:", planOut, StringComparison.Ordinal);
        Assert.Empty(backups.Restored.Where(static r => r.Target.Contains("restore", StringComparison.Ordinal)).Skip(1));
        Assert.Contains("kept as shop_before_", restoreOut, StringComparison.Ordinal);
        Assert.Contains("restores whole", verifyOut, StringComparison.Ordinal);
        Assert.StartsWith("shop_rehearsal_", copyOut, StringComparison.Ordinal);
        Assert.StartsWith("Dropped shop_rehearsal_", dropOut, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_fails_says_why_and_exits_one()
    {
        var (backups, runner, restorer) = Create();
        await TakeFullThenLog(runner);
        backups.Broken = true;
        using var services = new ServiceCollection().AddSingleton(runner).AddSingleton(restorer).BuildServiceProvider();

        var (restored, _, restoreError) = await Command(services, "db", "restore");
        var (verified, verifyOut, _) = await Command(services, "db", "verify-backup");
        var (dropped, _, dropError) = await Command(services, "db", "drop-copy", "shop");
        var (unnamed, _, unnamedError) = await Command(services, "db", "drop-copy");

        Assert.Equal(1, restored);
        Assert.Contains("failed its check", restoreError, StringComparison.Ordinal);
        Assert.Equal(1, verified);
        Assert.Contains("does NOT restore whole", verifyOut, StringComparison.Ordinal);
        Assert.Equal(1, dropped);
        Assert.Contains("refused", dropError, StringComparison.Ordinal);
        Assert.Equal(2, unnamed);
        Assert.Contains("needs the copy's name", unnamedError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_backup_command_without_a_destination_keeps_the_backup_on_the_box_and_says_where()
    {
        var (_, runner, restorer) = Create(destination: false);
        using var services = new ServiceCollection().AddSingleton(runner).AddSingleton(restorer).BuildServiceProvider();

        var (exit, output, _) = await Command(services, "db", "backup");

        Assert.Equal(0, exit);
        Assert.Contains("stays on this box", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_restore_to_a_moment_before_every_backup_is_refused()
    {
        var (_, runner, restorer) = Create();
        await TakeFullThenLog(runner);
        using var services = new ServiceCollection().AddSingleton(runner).AddSingleton(restorer).BuildServiceProvider();

        var (exit, _, error) = await Command(services, "db", "restore", "--at", "2026-12-01T00:00:00Z");
        var (wrong, _, usage) = await Command(services, "db", "restore", "--at", "never");

        Assert.Equal(1, exit);
        Assert.Contains("no whole backup of shop", error, StringComparison.Ordinal);
        Assert.Equal(2, wrong);
        Assert.Contains("is not a moment", usage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_schedule_takes_what_is_due_and_pings_the_heartbeat()
    {
        var pinged = 0;
        var http = new HttpClient(new Answering(_ =>
        {
            pinged++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var options = new DatabaseBackupOptions { Heartbeat = "https://hc-ping.com/x", VerifyEvery = TimeSpan.FromDays(7), ReadSas = "sp=rl" };
        var (backups, runner, restorer) = Create(http: http, options: options);
        var schedule = new DatabaseBackupService(runner, restorer, options, _clock, NullLogger<DatabaseBackupService>.Instance);

        await schedule.RunDue(TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await schedule.RunDue(TestContext.Current.CancellationToken);

        Assert.Equal([BackupKind.Full], backups.Taken);
        Assert.Equal(1, pinged);
        Assert.Single(backups.Restored); // the weekly verification, due on the first run
    }

    [Fact]
    public async Task A_failed_scheduled_backup_is_logged_and_the_schedule_goes_on()
    {
        var (backups, runner, restorer) = Create();
        backups.FailBackup = true;
        var schedule = new DatabaseBackupService(runner, restorer, new DatabaseBackupOptions(), _clock, NullLogger<DatabaseBackupService>.Instance);

        var ran = await Record.ExceptionAsync(() => schedule.RunDue(TestContext.Current.CancellationToken));

        Assert.Null(ran);
    }

    [Fact]
    public async Task The_schedule_starts_and_stops_with_the_host()
    {
        var (backups, runner, restorer) = Create();
        var schedule = new DatabaseBackupService(runner, restorer, new DatabaseBackupOptions(), _clock, NullLogger<DatabaseBackupService>.Instance);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        await schedule.StartAsync(stop.Token);
        while (backups.Taken.Count == 0)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await schedule.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(BackupKind.Full, backups.Taken[0]);
    }

    private async Task TakeFullThenLog(BackupRunner runner)
    {
        await runner.Take(BackupKind.Full, null, TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromMinutes(15));
        await runner.Take(BackupKind.Log, null, TestContext.Current.CancellationToken);
    }

    private static async Task<(int Exit, string Output, string Error)> Command(IServiceProvider services, params string[] command)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await BackupCommands.RunAsync(services, command, output, error, TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    private (InMemoryBackups Backups, BackupRunner Runner, BackupRestorer Restorer) Create(
        bool destination = true, HttpClient? http = null, DatabaseBackupOptions? options = null)
    {
        var staging = new BackupStaging(Staging, Staging);
        var backups = new InMemoryBackups(staging, _clock);
        var runner = new BackupRunner(
            backups,
            staging,
            destination ? new DirectoryBackupDestination(Offsite) : null,
            options ?? new DatabaseBackupOptions(),
            http ?? new HttpClient(new Answering(static _ => new HttpResponseMessage(HttpStatusCode.OK))),
            _clock,
            NullLogger<BackupRunner>.Instance);
        return (backups, runner, new BackupRestorer(backups, runner, _clock));
    }

    /// <summary>A database server in memory: backups are files of text, a restore remembers what it read.</summary>
    private sealed class InMemoryBackups(BackupStaging staging, TimeProvider clock) : IDatabaseBackups
    {
        public string Database => "shop";

        public List<BackupKind> Taken { get; } = [];

        public List<(string Target, List<string> Contents)> Restored { get; } = [];

        public List<string> Dropped { get; } = [];

        public List<string> Copies { get; } = [];

        public (string Restored, string KeepAs)? Swapped { get; private set; }

        public bool Broken { get; set; }

        public bool FailRestore { get; set; }

        public bool FailBackup { get; set; }

        public async Task<BackupName> BackUp(BackupKind kind, string? label, CancellationToken cancellationToken)
        {
            if (FailBackup)
            {
                throw new InvalidOperationException("the server is down");
            }

            Taken.Add(kind);
            var name = BackupName.At(Database, kind, clock.GetUtcNow(), label, kind == BackupKind.Log ? "trn" : "bak", gzipped: true);
            Directory.CreateDirectory(staging.Directory);
            await File.WriteAllTextAsync(staging.Local(name.ServerFile), "pages of " + kind, cancellationToken);
            await staging.Gzip(name.ServerFile, cancellationToken);
            return name;
        }

        public async Task Restore(IReadOnlyList<string> files, string target, DateTimeOffset? stopAt, CancellationToken cancellationToken)
        {
            var contents = new List<string>();
            foreach (var file in files)
            {
                contents.Add(await File.ReadAllTextAsync(file, cancellationToken));
            }

            Restored.Add((target, contents));
            if (FailRestore)
            {
                throw new InvalidOperationException("the log chain is broken");
            }
        }

        public Task Swap(string restored, string keepAs, CancellationToken cancellationToken)
        {
            Swapped = (restored, keepAs);
            return Task.CompletedTask;
        }

        public Task Copy(string copy, CancellationToken cancellationToken)
        {
            Copies.Add(copy);
            return Task.CompletedTask;
        }

        public Task Drop(string copy, CancellationToken cancellationToken)
        {
            CopyNames.Ensure(Database, copy);
            Dropped.Add(copy);
            return Task.CompletedTask;
        }

        public Task<BackupCheck> Check(string restored, CancellationToken cancellationToken) =>
            Task.FromResult(new BackupCheck([("dbo.Orders", 3L)], Broken ? ["[dbo].[Orders] breaks [FK_Orders_Shops]"] : []));
    }

    private sealed class Answering(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
