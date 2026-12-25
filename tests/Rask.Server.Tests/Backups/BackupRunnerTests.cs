using System.IO.Compression;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>
/// A backup is taken into the staging directory and sent from it, oldest first; one that fails to go waits there for the
/// next run, so a log backup missing from the destination never silently breaks the chain after it.
/// </summary>
public sealed class BackupRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rask-backups-" + Guid.NewGuid().ToString("N"));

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
    public async Task A_scheduled_backup_is_sent_and_leaves_the_box_and_the_schedule_remembers_it()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 3, 2, 30, 0, TimeSpan.Zero));
        var runner = Runner(clock, new DirectoryBackupDestination(Offsite));

        var (taken, sent) = await runner.Take(BackupKind.Full, null, CancellationToken.None);

        Assert.True(sent);
        Assert.Equal("shop_full_20261203T023000Z.bak.gz", taken.File);
        Assert.True(File.Exists(Path.Combine(Offsite, "shop", "2026", "12", taken.File)));
        Assert.Empty(new BackupStaging(Staging, Staging).Waiting("shop"));
        Assert.Equal(clock.GetUtcNow(), BackupState.Read(new BackupStaging(Staging, Staging), "shop").Full);
    }

    [Fact]
    public async Task A_copy_only_backup_leaves_the_schedule_as_it_was()
    {
        var runner = Runner(new ManualClock(), new DirectoryBackupDestination(Offsite));

        await runner.Take(BackupKind.Copy, "pre-deploy", CancellationToken.None);

        var state = BackupState.Read(new BackupStaging(Staging, Staging), "shop");
        Assert.Null(state.Full);
        Assert.Null(state.Log);
    }

    [Fact]
    public async Task A_backup_that_cannot_be_sent_waits_on_the_box_and_goes_with_the_next_run_first()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 3, 2, 30, 0, TimeSpan.Zero));
        var failing = new FlakyDestination(new DirectoryBackupDestination(Offsite)) { Failing = true };
        var runner = Runner(clock, failing);
        var (first, sentFirst) = await runner.Take(BackupKind.Full, null, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(15));
        failing.Failing = false;

        var (second, sentSecond) = await runner.Take(BackupKind.Log, null, CancellationToken.None);

        Assert.False(sentFirst);
        Assert.True(sentSecond);
        Assert.Equal([first.Path, second.Path], failing.Added);
    }

    [Fact]
    public async Task Without_a_destination_a_backup_stays_in_the_staging_directory()
    {
        var runner = Runner(new ManualClock(), destination: null);

        var (taken, sent) = await runner.Take(BackupKind.Copy, null, CancellationToken.None);

        Assert.True(sent);
        Assert.True(File.Exists(Path.Combine(Staging, taken.File)));
    }

    [Fact]
    public async Task A_directory_destination_deletes_what_is_past_retention()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero));
        var runner = Runner(clock, new DirectoryBackupDestination(Offsite));
        var (old, _) = await runner.Take(BackupKind.Full, null, CancellationToken.None);
        clock.Advance(TimeSpan.FromDays(31));

        var (fresh, _) = await runner.Take(BackupKind.Full, null, CancellationToken.None);

        var kept = await new DirectoryBackupDestination(Offsite).List("shop/", CancellationToken.None);
        Assert.Equal([fresh.Path], kept);
        Assert.DoesNotContain(old.Path, kept);
    }

    [Fact]
    public async Task A_directory_destination_never_writes_over_a_backup_already_there()
    {
        var destination = new DirectoryBackupDestination(Offsite);
        await destination.Add("shop/a.bak", new MemoryStream([1]), CancellationToken.None);

        await destination.Add("shop/a.bak", new MemoryStream([2, 2]), CancellationToken.None);

        Assert.Equal([1], await File.ReadAllBytesAsync(Path.Combine(Offsite, "shop", "a.bak"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_gzipped_backup_comes_back_as_the_servers_file_under_a_name_no_send_takes_for_a_backup()
    {
        var staging = new BackupStaging(Staging, "/var/opt/mssql/backup");
        var name = BackupName.At("shop", BackupKind.Full, new ManualClock().GetUtcNow(), null, "bak", gzipped: true);
        using var packed = new MemoryStream();
        await using (var gzip = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            await gzip.WriteAsync("the backup"u8.ToArray(), TestContext.Current.CancellationToken);
        }

        var local = await staging.Receive(name, into => into.WriteAsync(packed.ToArray(), TestContext.Current.CancellationToken).AsTask(), CancellationToken.None);

        Assert.Equal("the backup", await File.ReadAllTextAsync(local, TestContext.Current.CancellationToken));
        Assert.Equal("/var/opt/mssql/backup/shop_full_20260101T000000Z.bak.restore", staging.ForServer(local));
        Assert.Empty(staging.Waiting("shop"));
    }

    [Fact]
    public async Task The_heartbeat_is_pinged_with_a_get()
    {
        var pinged = new List<Uri>();
        var http = new HttpClient(new Answering(request =>
        {
            pinged.Add(request.RequestUri!);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var runner = Runner(new ManualClock(), null, http, heartbeat: "https://hc-ping.com/abc");

        await runner.Beat(CancellationToken.None);

        Assert.Equal([new Uri("https://hc-ping.com/abc")], pinged);
    }

    [Fact]
    public async Task The_schedule_takes_what_is_due_at_start_and_at_each_tick_and_stops_without_a_fault()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 3, 2, 30, 0, TimeSpan.Zero), holdTimers: true);
        var runner = Runner(clock, destination: null);
        var staging = new BackupStaging(Staging, Staging);
        using var schedule = new DatabaseBackupService(
            runner, new BackupRestorer(new FileWritingBackups(staging, clock), runner, clock),
            new DatabaseBackupOptions { LogEvery = DatabaseBackupService.Tick }, clock, NullLogger<DatabaseBackupService>.Instance);

        await schedule.StartAsync(CancellationToken.None);
        await WaitFor.True(() => BackupState.Read(staging, "shop").Full is not null, "the start takes a whole backup");
        clock.Advance(DatabaseBackupService.Tick);
        await WaitFor.True(() => BackupState.Read(staging, "shop") is { Full: { } full, Log: { } log } && log > full, "the tick takes the log");
        await schedule.StopAsync(CancellationToken.None);

        Assert.True(schedule.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Equal(clock.GetUtcNow(), BackupState.Read(staging, "shop").Log);
    }

    [Fact]
    public async Task Without_a_heartbeat_nothing_is_pinged()
    {
        var pinged = 0;
        var http = new HttpClient(new Answering(_ =>
        {
            pinged++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var runner = Runner(new ManualClock(), null, http, heartbeat: " ");

        await runner.Beat(CancellationToken.None);

        Assert.Equal(0, pinged);
    }

    [Fact]
    public async Task A_heartbeat_the_monitor_refuses_or_cannot_be_reached_is_only_logged()
    {
        var refused = Runner(new ManualClock(), null, new HttpClient(new Answering(static _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))),
            heartbeat: "https://hc-ping.com/abc");
        var unreachable = Runner(new ManualClock(), null, new HttpClient(new Answering(static _ => throw new HttpRequestException("no route"))),
            heartbeat: "https://hc-ping.com/abc");

        var whenRefused = await Record.ExceptionAsync(() => refused.Beat(CancellationToken.None));
        var whenUnreachable = await Record.ExceptionAsync(() => unreachable.Beat(CancellationToken.None));

        Assert.Null(whenRefused);
        Assert.Null(whenUnreachable);
    }

    private BackupRunner Runner(TimeProvider clock, IBackupDestination? destination, HttpClient? http = null, string? heartbeat = null)
    {
        var staging = new BackupStaging(Staging, Staging);
        return new BackupRunner(
            new FileWritingBackups(staging, clock),
            staging,
            destination,
            new DatabaseBackupOptions { Heartbeat = heartbeat },
            http ?? new HttpClient(new Answering(static _ => new HttpResponseMessage(HttpStatusCode.OK))),
            clock,
            NullLogger<BackupRunner>.Instance);
    }

    /// <summary>A provider whose backup is a small file the "server" writes into staging, gzipped as Express's would be.</summary>
    private sealed class FileWritingBackups(BackupStaging staging, TimeProvider clock) : IDatabaseBackups
    {
        public string Database => "shop";

        public async Task<BackupName> BackUp(BackupKind kind, string? label, CancellationToken cancellationToken)
        {
            var name = BackupName.At(Database, kind, clock.GetUtcNow(), label, kind == BackupKind.Log ? "trn" : "bak", gzipped: true);
            Directory.CreateDirectory(staging.Directory);
            await File.WriteAllTextAsync(staging.Local(name.ServerFile), "pages of " + kind, cancellationToken);
            await staging.Gzip(name.ServerFile, cancellationToken);
            return name;
        }

        public Task Restore(IReadOnlyList<string> files, string target, DateTimeOffset? stopAt, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task Swap(string restored, string keepAs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task Copy(string copy, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task Drop(string copy, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BackupCheck> Check(string restored, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FlakyDestination(IBackupDestination inner) : IBackupDestination
    {
        public bool Failing { get; set; }

        public List<string> Added { get; } = [];

        public string Describe => inner.Describe;

        public bool Prunes => false;

        public async Task Add(string path, Stream content, CancellationToken cancellationToken)
        {
            if (Failing)
            {
                throw new HttpRequestException("unreachable");
            }

            await inner.Add(path, content, cancellationToken);
            Added.Add(path);
        }

        public Task<IReadOnlyList<string>> List(string prefix, CancellationToken cancellationToken) => inner.List(prefix, cancellationToken);

        public Task Download(string path, Stream into, CancellationToken cancellationToken) => inner.Download(path, into, cancellationToken);

        public Task<int> Prune(string prefix, DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed class Answering(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
