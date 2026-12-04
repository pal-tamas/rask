using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
/// <c>rask db backup|restore|backups|verify-backup --remote</c> on an app on a database server: the app's own command runs
/// inside its running container, with its own settings — the CLI holds no connection string, and the read SAS a restore
/// needs reaches the container only through an owner-only env file. An app on SQLite answers that it has none, and its
/// file is copied as before.
/// </summary>
public sealed class DbServerBackupTests
{
    private const string Entrypoint = """["dotnet","Shop.dll"]""";

    private static (DbCommand Command, FakeFileSystem Fs) Create(FakeProcessRunner runner, StringConsole console, string? readSas = null)
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"shop"}""");
        var command = new DbCommand(console, fs, runner, "/proj") { ReadEnvironment = name => name == DbCommand.ReadSasVariable ? readSas : null };
        return (command, fs);
    }

    private static Func<IReadOnlyList<string>, ProcessResult> App(Func<IReadOnlyList<string>, ProcessResult> exec) => args =>
        args.Contains("ps") && args.Contains("label=rask.app=shop") ? new ProcessResult(0, "shop-green\n", string.Empty)
        : args.Contains("{{json .Config.Entrypoint}}") ? new ProcessResult(0, Entrypoint + "\n", string.Empty)
        : args.Contains("exec") ? exec(args)
        : new ProcessResult(0, string.Empty, string.Empty);

    [Fact]
    public async Task A_remote_backup_runs_the_apps_own_command_inside_its_running_container()
    {
        var runner = new FakeProcessRunner { CaptureHandler = App(_ => new ProcessResult(0, "Backed up shop to https://acct.blob.core.windows.net/backups/shop/2026/12/shop_copy_20261203T091500Z.bak.gz.\n", string.Empty)) };
        var console = new StringConsole();
        var (command, _) = Create(runner, console);

        var exit = await command.ExecuteAsync(["backup", "--remote"], CancellationToken.None);

        Assert.Equal(0, exit);
        var exec = Assert.Single(runner.Invocations, static i => i.Arguments.Contains("exec"));
        Assert.Equal(["-H", "ssh://deploy@box", "exec", "shop-green", "dotnet", "Shop.dll", "rask", "db", "backup"], exec.Arguments);
        Assert.Contains("Backed up shop to https://", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Any(static a => a.Contains("VACUUM INTO", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task An_app_on_sqlite_answers_it_has_no_server_backups_and_its_file_is_copied_as_before()
    {
        var runner = new FakeProcessRunner { CaptureHandler = App(_ => new ProcessResult(AppExec.NotHere, string.Empty, "on SQLite")) };
        var (command, _) = Create(runner, new StringConsole());

        await command.ExecuteAsync(["backup", "--remote"], CancellationToken.None);

        Assert.Contains(runner.Invocations, static i => i.Arguments.Any(static a => a.Contains("VACUUM INTO", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task An_app_whose_rask_predates_the_commands_is_backed_up_as_before()
    {
        var runner = new FakeProcessRunner { CaptureHandler = App(_ => new ProcessResult(2, string.Empty, "Unknown command 'rask db backup'.")) };
        var (command, _) = Create(runner, new StringConsole());

        await command.ExecuteAsync(["backup", "--remote"], CancellationToken.None);

        Assert.Contains(runner.Invocations, static i => i.Arguments.Any(static a => a.Contains("VACUUM INTO", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_read_sas_reaches_the_container_in_an_owner_only_env_file_never_on_the_command_line()
    {
        var runner = new FakeProcessRunner { CaptureHandler = App(_ => new ProcessResult(0, "2026-12-03 02:30:00Z  full  -  shop/2026/12/shop_full_20261203T023000Z.bak.gz\n", string.Empty)) };
        var console = new StringConsole();
        var (command, fs) = Create(runner, console, readSas: "sv=2023-11-03&sp=rl&sig=secret");

        var exit = await command.ExecuteAsync(["backups", "--remote"], CancellationToken.None);

        Assert.Equal(0, exit);
        var exec = Assert.Single(runner.Invocations, static i => i.Arguments.Contains("exec"));
        Assert.DoesNotContain(exec.Arguments, static a => a.Contains("sig=secret", StringComparison.Ordinal));
        var envFile = exec.Arguments[exec.Arguments.ToList().IndexOf("--env-file") + 1];
        Assert.Contains(fs.SecretFiles, path => path.EndsWith(Path.GetFileName(envFile), StringComparison.Ordinal));
        Assert.Contains(fs.Written.Values, static text => text.Contains("Rask__Backups__ReadSas=sv=2023-11-03&sp=rl&sig=secret", StringComparison.Ordinal));
        Assert.False(fs.FileExists(envFile), "the env file is deleted once the command ran");
        Assert.Contains("shop_full_20261203T023000Z.bak.gz", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_restore_to_a_moment_says_its_plan_before_it_restores()
    {
        var runner = new FakeProcessRunner
        {
            CaptureHandler = App(args => args.Contains("--dry-run")
                ? new ProcessResult(0, "Restore to 2026-12-03 09:15:00Z: shop_full_20261203T023000Z.bak.gz, shop_log_20261203T091500Z.trn.gz\n", string.Empty)
                : new ProcessResult(0, "Restored. The database it replaced is kept as shop_before_20261203101500.\n", string.Empty)),
        };
        var console = new StringConsole();
        var (command, _) = Create(runner, console);

        var exit = await command.ExecuteAsync(["restore", "--remote", "--at", "2026-12-03T09:15:00Z", "--yes"], CancellationToken.None);

        Assert.Equal(0, exit);
        var execs = runner.Invocations.Where(static i => i.Arguments.Contains("exec")).ToList();
        Assert.Equal(2, execs.Count);
        Assert.Equal(["rask", "db", "restore", "--dry-run", "--at", "2026-12-03T09:15:00Z"], execs[0].Arguments.Skip(6));
        Assert.Equal(["rask", "db", "restore", "--at", "2026-12-03T09:15:00Z"], execs[1].Arguments.Skip(6));
        Assert.Contains("kept as shop_before_20261203101500", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("stop"));
    }

    [Fact]
    public async Task A_restore_with_no_file_of_an_app_on_sqlite_asks_for_the_file()
    {
        var runner = new FakeProcessRunner { CaptureHandler = App(_ => new ProcessResult(AppExec.NotHere, string.Empty, string.Empty)) };
        var console = new StringConsole();
        var (command, _) = Create(runner, console);

        var exit = await command.ExecuteAsync(["restore", "--remote", "--yes"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("needs the backup file to restore", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Listing_backups_is_for_a_deployed_app()
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var (command, _) = Create(runner, console);

        var exit = await command.ExecuteAsync(["backups"], CancellationToken.None);

        Assert.NotEqual(0, exit);
        Assert.Contains("add --remote", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task A_moment_is_only_for_a_remote_restore()
    {
        var console = new StringConsole();
        var (command, _) = Create(new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["backup", "--remote", "--at", "2026-12-03T09:15:00Z"], CancellationToken.None);

        Assert.NotEqual(0, exit);
        Assert.Contains("--at only applies to 'rask db restore --remote'", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""["dotnet","Shop.dll"]""", new[] { "dotnet", "Shop.dll" })]
    [InlineData("null", new string[0])]
    [InlineData("true", new string[0])]
    public void An_entrypoint_is_read_from_dockers_json(string json, string[] expected)
    {
        var entrypoint = AppExec.ParseEntrypoint(json);

        Assert.Equal(expected, entrypoint);
    }
}
