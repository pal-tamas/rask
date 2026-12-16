using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
/// Before a deploy migrates an app on a database server, while the running version still serves: a backup is taken
/// (COPY_ONLY, sent off the box), and the new image's migrations are rehearsed on a fresh copy of the database — the real
/// database is migrated only once they passed there, and the copy is dropped either way. On PostgreSQL the box takes the
/// backup and makes the copy (pg-backup.sh's dump, copy and drop-copy over ssh), as the running app does on SQL Server.
/// </summary>
public sealed partial class DeployCommandTests
{
    private const string AddThings = "20261203000000_AddThings\n";

    private const string Copy = "demo_rehearsal_20261203091542";

    private const string AppDatabase = "Rask__ConnectionStrings__App=Server=mssql-demo;Database=demo;User ID=demo_app;Password=pw";

    private static Func<IReadOnlyList<string>, ProcessResult> Protecting(
        Func<IReadOnlyList<string>, ProcessResult> inner, int backupExit = 0, int rehearsalExit = 0, string backupError = "") => args =>
        args.Contains("label=rask.app=demo") ? new ProcessResult(0, "demo-blue\n", string.Empty)
        : args.Contains("{{json .Config.Entrypoint}}") ? new ProcessResult(0, """["dotnet","Demo.dll"]""", string.Empty)
        : args.Contains("exec") && args.Contains("backup") ? new ProcessResult(backupExit, backupExit == 0 ? "Backed up demo to /mnt/backups/demo/2026/12/demo_copy_20261203T091542Z_pre-deploy.bak.\n" : string.Empty, backupError)
        : args.Contains("exec") && args.Contains("copy") ? new ProcessResult(0, Copy + "\n", string.Empty)
        : args.Contains("exec") && args.Contains("drop-copy") ? new ProcessResult(0, $"Dropped {Copy}.\n", string.Empty)
        : args.Contains("demo-rehearsal") && args.Contains("{{.State.Running}}") ? new ProcessResult(0, "false\n", string.Empty)
        : args.Contains("demo-rehearsal") && args.Contains("{{.State.ExitCode}}") ? new ProcessResult(0, $"{rehearsalExit}\n", string.Empty)
        : inner(args);

    private async Task<(int Exit, List<ProcessInvocation> All, FakeFileSystem Fs, StringConsole Console)> DeployProtected(int backupExit = 0, int rehearsalExit = 0, string backupError = "")
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Protecting(Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => AddThings, migrateExit: 0), backupExit, rehearsalExit, backupError),
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo", "--env", AppDatabase], CancellationToken.None);

        return (exit, runner.Invocations.ToList(), fs, console);
    }

    [Fact]
    public async Task A_migration_is_backed_up_for_then_rehearsed_on_a_copy_then_run_for_real()
    {
        var (exit, all, fs, _) = await DeployProtected();

        Assert.Equal(0, exit);
        var backedUp = all.FindIndex(static i => i.Arguments is [.., "exec", "demo-blue", "dotnet", "Demo.dll", "rask", "db", "backup", "--label", "pre-deploy"]);
        var copied = all.FindIndex(static i => i.Arguments is [.., "rask", "db", "copy"]);
        var rehearsed = all.FindIndex(static i => i.Arguments.Contains("demo-rehearsal") && i.Arguments.Contains("migrate"));
        var dropped = all.FindIndex(static i => i.Arguments is [.., "rask", "db", "drop-copy", Copy]);
        var migrated = all.FindIndex(static i => i.Arguments.Contains("demo-migrate") && i.Arguments.Contains("migrate"));
        Assert.True(backedUp >= 0 && backedUp < copied && copied < rehearsed && rehearsed < dropped && dropped < migrated,
            "backed up, copied, rehearsed on the copy, the copy dropped, and only then migrated for real");
        Assert.Contains(fs.Written.Values, static text => text.Contains($"Database={Copy}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_migration_that_fails_on_the_copy_never_reaches_the_database_and_the_copy_is_dropped()
    {
        var (exit, all, _, console) = await DeployProtected(rehearsalExit: 1);

        Assert.Equal(1, exit);
        Assert.Contains(all, static i => i.Arguments is [.., "rask", "db", "drop-copy", Copy]);
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("demo-migrate") && i.Arguments.Contains("migrate"));
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("stop") && i.Arguments.Contains("demo-blue"));
        Assert.Contains("The migrations failed on a copy of the database", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_backup_that_fails_stops_the_deploy_before_anything_changes()
    {
        var (exit, all, _, console) = await DeployProtected(backupExit: 1, backupError: "rask db backup failed: disk full");

        Assert.Equal(1, exit);
        Assert.DoesNotContain(all, static i => i.Arguments is [.., "rask", "db", "copy"]);
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("demo-migrate"));
        Assert.Contains("Could not back demo up before migrating — nothing was changed: rask db backup failed: disk full", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_on_sqlite_migrates_as_before_with_no_copy()
    {
        var (exit, all, _, _) = await DeployProtected(backupExit: AppExec.NotHere);

        Assert.Equal(0, exit);
        Assert.DoesNotContain(all, static i => i.Arguments is [.., "rask", "db", "copy"]);
        Assert.Contains(all, static i => i.Arguments.Contains("demo-migrate") && i.Arguments.Contains("migrate"));
    }

    private const string PgCopy = "demo_rehearsal_20261215101500";

    private const string PgDatabase = "Rask__ConnectionStrings__App=Host=pg-rask;Database=demo;Username=demo_app;Password=pw";

    private static bool BoxStep(IReadOnlyList<string> args, string step) =>
        args.Count > 0 && args[^1].Contains($" pg-backup '{step}'", StringComparison.Ordinal);

    // An app on PostgreSQL: it answers where its database is, and the box takes the dump and makes and drops the copy.
    private async Task<(int Exit, List<ProcessInvocation> All, FakeFileSystem Fs, StringConsole Console)> DeployProtectedOnPostgres(int dumpExit = 0, int rehearsalExit = 0)
    {
        var fs = new FakeFileSystem();
        var inner = Protecting(Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => AddThings, migrateExit: 0), rehearsalExit: rehearsalExit);
        var runner = new FakeProcessRunner
        {
            CaptureHandler = args =>
                args.Contains("exec") && args.Contains("backup") ? new ProcessResult(AppExec.OnTheBox, "provider=postgres server=pg-rask database=demo\n", "On PostgreSQL the box takes this database's backups.")
                : BoxStep(args, "copy") ? new ProcessResult(0, PgCopy + "\n", string.Empty)
                : BoxStep(args, "drop-copy") ? new ProcessResult(0, $"Dropped {PgCopy}.\n", string.Empty)
                : inner(args),
            RunHandler = args => BoxStep(args, "dump") ? dumpExit : 0,
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo", "--env", PgDatabase], CancellationToken.None);

        return (exit, runner.Invocations.ToList(), fs, console);
    }

    [Fact]
    public async Task On_postgres_the_box_takes_the_backup_and_the_copy_the_migrations_are_rehearsed_on()
    {
        var (exit, all, fs, _) = await DeployProtectedOnPostgres();

        Assert.Equal(0, exit);
        var backedUp = all.FindIndex(static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith(" pg-backup 'dump' 'demo' 'copy' 'pre-deploy'", StringComparison.Ordinal));
        var copied = all.FindIndex(static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith(" pg-backup 'copy' 'demo'", StringComparison.Ordinal));
        var rehearsed = all.FindIndex(static i => i.Arguments.Contains("demo-rehearsal") && i.Arguments.Contains("migrate"));
        var dropped = all.FindIndex(static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith($" pg-backup 'drop-copy' 'demo' '{PgCopy}'", StringComparison.Ordinal));
        var migrated = all.FindIndex(static i => i.Arguments.Contains("demo-migrate") && i.Arguments.Contains("migrate"));
        Assert.True(backedUp >= 0 && backedUp < copied && copied < rehearsed && rehearsed < dropped && dropped < migrated,
            "the box's dump, the box's copy, rehearsed on the copy, the copy dropped, and only then migrated for real");
        Assert.Contains(fs.Written.Values, static text => text.Contains($"Database={PgCopy}", StringComparison.Ordinal));
        Assert.DoesNotContain(all, static i => i.Arguments is [.., "rask", "db", "copy"]);
    }

    [Fact]
    public async Task On_postgres_a_dump_that_fails_stops_the_deploy_before_anything_changes()
    {
        var (exit, all, _, console) = await DeployProtectedOnPostgres(dumpExit: 1);

        Assert.Equal(1, exit);
        Assert.DoesNotContain(all, static i => BoxStep(i.Arguments, "copy"));
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("demo-migrate"));
        Assert.Contains("Could not back demo up before migrating — nothing was changed", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_postgres_a_migration_that_fails_on_the_copy_never_reaches_the_database_and_the_box_drops_the_copy()
    {
        var (exit, all, _, console) = await DeployProtectedOnPostgres(rehearsalExit: 1);

        Assert.Equal(1, exit);
        Assert.Contains(all, static i => BoxStep(i.Arguments, "drop-copy"));
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("demo-migrate") && i.Arguments.Contains("migrate"));
        Assert.Contains("The migrations failed on a copy of the database", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rehearsal_points_the_connection_string_at_the_copy_and_nothing_else()
    {
        var pointed = DeployCommand.PointedAt([AppDatabase, "TZ=Europe/Budapest"], Copy);

        Assert.NotNull(pointed);
        Assert.Contains("TZ=Europe/Budapest", pointed);
        var connection = Assert.Single(pointed, static e => e.StartsWith("Rask__ConnectionStrings__App=", StringComparison.Ordinal));
        Assert.Contains($"Database={Copy}", connection, StringComparison.Ordinal);
        Assert.Contains("User ID=demo_app", connection, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("other_rehearsal_20261203091542")]
    [InlineData("demo")]
    public void A_copy_not_named_after_the_apps_database_is_never_pointed_at(string copy)
    {
        var pointed = DeployCommand.PointedAt([AppDatabase], copy);

        Assert.Null(pointed);
    }

    [Theory]
    [InlineData("/srv/mssql/demo/backup:/var/opt/mssql/backup", true)]
    [InlineData("/srv/a:/b:ro", true)]
    [InlineData("relative:/b", false)]
    [InlineData("/a:/b:rw,z", false)]
    [InlineData("/a", false)]
    [InlineData("/a b:/c", false)]
    public void A_volume_is_two_absolute_paths(string volume, bool valid)
    {
        Assert.Equal(valid, DeployCommand.VolumeError(volume) is null);
    }

    [Fact]
    public void A_volume_from_deploy_json_is_mounted_into_the_app_container()
    {
        var args = DockerCommands.BuildRunArguments("deploy@box", "demo", "demo.example.com", "green", 8080, [], volumes: ["/srv/mssql/demo/backup:/var/opt/mssql/backup"]);

        var at = args.ToList().IndexOf("/srv/mssql/demo/backup:/var/opt/mssql/backup");
        Assert.True(at > 0 && args[at - 1] == "-v");
    }
}
