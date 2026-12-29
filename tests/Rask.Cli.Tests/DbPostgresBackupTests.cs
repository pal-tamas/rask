using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
/// <c>rask db backup|backups|restore|verify-backup --remote</c> on an app on PostgreSQL: the app answers only where its
/// database is (exit 5), and the CLI runs <c>pg-backup.sh</c>'s step on the box over ssh, the tools inside the server's
/// container. A secret reaches the box only in an owner-only file copied with scp and removed there; <c>--setup</c> asks
/// where first and takes nothing; a restore says the box's plan and asks before it restores.
/// </summary>
public sealed class DbPostgresBackupTests
{
    private const string Entrypoint = """["dotnet","Billing.dll"]""";
    private const string Where = "provider=postgres server=pg-rask database=billing";

    private static (DbCommand Command, FakeFileSystem Fs) Create(FakeProcessRunner runner, StringConsole console, Dictionary<string, string>? environment = null)
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"billing"}""");
        var command = new DbCommand(console, fs, runner, "/proj") { ReadEnvironment = name => environment?.GetValueOrDefault(name) };
        return (command, fs);
    }

    private static FakeProcessRunner App(Func<IReadOnlyList<string>, ProcessResult> exec, Func<IReadOnlyList<string>, int>? run = null) => new()
    {
        CaptureHandler = args =>
            args.Contains("ps") && args.Contains("label=rask.app=billing") ? new ProcessResult(0, "billing-green\n", string.Empty)
            : args.Contains("{{json .Config.Entrypoint}}") ? new ProcessResult(0, Entrypoint + "\n", string.Empty)
            : args.Contains("exec") ? exec(args)
            : new ProcessResult(0, string.Empty, string.Empty),
        RunHandler = run,
    };

    private static ProcessResult OnTheBox(IReadOnlyList<string> _) => new(AppExec.OnTheBox, Where + "\n", "On PostgreSQL the box takes this database's backups.");

    private static ProcessInvocation Step(FakeProcessRunner runner, string step) =>
        Assert.Single(runner.Invocations, i => i.FileName == "ssh" && i.Arguments[^1].Contains($" pg-backup '{step}'", StringComparison.Ordinal));

    [Fact]
    public async Task A_backup_of_an_app_on_postgres_is_a_dump_the_box_takes_with_the_servers_own_tools()
    {
        var runner = App(OnTheBox);
        var (command, _) = Create(runner, new StringConsole());

        var exit = await command.ExecuteAsync(["backup", "--remote"], CancellationToken.None);

        Assert.Equal(0, exit);
        var step = Step(runner, "dump");
        Assert.EndsWith(" pg-backup 'dump' 'billing' 'copy' '-'", step.Arguments[^1], StringComparison.Ordinal);
        Assert.StartsWith("sudo bash -c '#!/usr/bin/env bash\nserver='\\''pg-rask'\\''", step.Arguments[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("script_b64=", step.Arguments[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Any(static a => a.Contains("VACUUM INTO", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_read_sas_reaches_the_box_in_an_owner_only_file_never_on_a_command_line()
    {
        var runner = App(OnTheBox);
        var (command, fs) = Create(runner, new StringConsole(), new() { [DbCommand.ReadSasVariable] = "sv=2023-11-03&sp=rl&sig=secret" });

        var exit = await command.ExecuteAsync(["backups", "--remote"], CancellationToken.None);

        Assert.Equal(0, exit);
        var scp = Assert.Single(runner.Invocations, static i => i.FileName == "scp");
        var name = scp.Arguments[^1]["deploy@box:".Length..];
        Assert.Matches("^\\.rask-pg-backup-[0-9a-f]{32}\\.env$", name);
        Assert.EndsWith($" pg-backup 'list' 'billing' '{name}'", Step(runner, "list").Arguments[^1], StringComparison.Ordinal);
        var ssh = runner.Invocations.Where(static i => i.FileName is "ssh" or "scp").SelectMany(static i => i.Arguments);
        Assert.DoesNotContain(ssh, static a => a.Contains("sig=secret", StringComparison.Ordinal));
        Assert.Contains(fs.SecretFiles, path => path.EndsWith(name, StringComparison.Ordinal));
        Assert.Contains(fs.Written.Values, static text => text == "READ_SAS=sv=2023-11-03&sp=rl&sig=secret\n");
        Assert.False(fs.FileExists(scp.Arguments[^2]), "the local copy is deleted once the step ran");
        Assert.Contains(runner.Invocations, i => i.FileName == "ssh" && i.Arguments[^1] == $"rm -f -- '{name}'");
    }

    [Fact]
    public async Task A_verification_without_a_read_sas_uploads_nothing_and_checks_the_boxs_own_dumps()
    {
        var runner = App(OnTheBox);
        var (command, _) = Create(runner, new StringConsole());

        var exit = await command.ExecuteAsync(["verify-backup", "--remote"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.EndsWith(" pg-backup 'verify' 'billing' '-'", Step(runner, "verify").Arguments[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "scp");
    }

    [Fact]
    public async Task A_step_that_fails_on_the_box_fails_the_command()
    {
        var runner = App(OnTheBox, run: static args => args[^1].Contains(" pg-backup 'verify'", StringComparison.Ordinal) ? 1 : 0);
        var (command, _) = Create(runner, new StringConsole());

        Assert.Equal(1, await command.ExecuteAsync(["verify-backup", "--remote"], CancellationToken.None));
    }

    [Fact]
    public async Task Setup_asks_where_first_takes_no_backup_and_brings_the_destination_in_a_file()
    {
        var runner = App(static args => args.Contains("where") ? new ProcessResult(0, Where + "\n", string.Empty) : new ProcessResult(99, string.Empty, "not asked"));
        var (command, fs) = Create(runner, new StringConsole(), new()
        {
            [PostgresBox.DestinationVariable] = "https://acct.blob.core.windows.net/backups",
            [PostgresBox.SasVariable] = "sp=c&sig=create",
            [PostgresBox.HeartbeatVariable] = "https://hc-ping.com/x",
        });

        var exit = await command.ExecuteAsync(["backup", "--remote", "--setup", "--yes"], CancellationToken.None);

        Assert.Equal(0, exit);
        var exec = Assert.Single(runner.Invocations, static i => i.Arguments.Contains("exec"));
        Assert.Equal(["rask", "db", "where"], exec.Arguments.Skip(6));
        var name = Assert.Single(runner.Invocations, static i => i.FileName == "scp").Arguments[^1]["deploy@box:".Length..];
        var step = Step(runner, "setup").Arguments[^1];
        Assert.EndsWith($" pg-backup 'setup' 'billing' 'yes' '{name}'", step, StringComparison.Ordinal);
        Assert.Contains("script_b64=", step, StringComparison.Ordinal);
        Assert.DoesNotContain("sig=create", step, StringComparison.Ordinal);
        Assert.Contains(fs.Written.Values, static text =>
            text == "BACKUP_URL=https://acct.blob.core.windows.net/backups\nBACKUP_SAS=sp=c&sig=create\nHEARTBEAT_URL=https://hc-ping.com/x\n");
    }

    [Fact]
    public async Task Setup_without_yes_never_allows_the_restart_and_without_settings_uploads_nothing()
    {
        var runner = App(static _ => new ProcessResult(0, Where + "\n", string.Empty));
        var (command, _) = Create(runner, new StringConsole());

        await command.ExecuteAsync(["backup", "--remote", "--setup"], CancellationToken.None);

        Assert.EndsWith(" pg-backup 'setup' 'billing' 'no' '-'", Step(runner, "setup").Arguments[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "scp");
    }

    [Fact]
    public async Task Setup_of_an_app_on_sql_server_is_refused_and_takes_no_backup()
    {
        var runner = App(static args => args.Contains("where")
            ? new ProcessResult(0, "provider=sqlserver server=mssql-billing database=billing\n", string.Empty)
            : new ProcessResult(0, "Backed up", string.Empty));
        var console = new StringConsole();
        var (command, _) = Create(runner, console);

        var exit = await command.ExecuteAsync(["backup", "--remote", "--setup"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("is for an app on PostgreSQL", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("backup"));
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "ssh");
    }

    [Fact]
    public async Task A_restore_of_an_app_on_postgres_says_the_boxs_plan_then_restores_to_the_moment_on_the_box()
    {
        var runner = App(OnTheBox);
        var (command, _) = Create(runner, new StringConsole());

        var exit = await command.ExecuteAsync(["restore", "--remote", "--at", "2026-12-03T10:15:00+01:00", "--yes"], CancellationToken.None);

        Assert.Equal(0, exit);
        var steps = runner.Invocations.Where(static i => i.FileName == "ssh" && i.Arguments[^1].Contains(" pg-backup 'restore'", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, steps.Count);
        Assert.EndsWith(" pg-backup 'restore' 'billing' '2026-12-03T09:15:00Z' 'plan'", steps[0].Arguments[^1], StringComparison.Ordinal);
        Assert.EndsWith(" pg-backup 'restore' 'billing' '2026-12-03T09:15:00Z' 'go'", steps[1].Arguments[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "scp");
    }

    [Fact]
    public async Task A_restore_without_a_moment_restores_the_newest_archived_one()
    {
        var runner = App(OnTheBox);
        var (command, _) = Create(runner, new StringConsole());

        var exit = await command.ExecuteAsync(["restore", "--remote", "--yes"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith(" pg-backup 'restore' 'billing' '-' 'go'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_restore_nobody_confirmed_only_says_the_plan_and_restores_nothing()
    {
        var runner = App(OnTheBox);
        var console = new StringConsole();
        var (command, _) = Create(runner, console);

        var exit = await command.ExecuteAsync(["restore", "--remote"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("Pass --yes to confirm", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains(runner.Invocations, static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith("'plan'", StringComparison.Ordinal));
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith("'go'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_plan_the_box_refuses_stops_the_restore_before_it_starts()
    {
        var runner = App(OnTheBox, run: static args => args[^1].EndsWith("'plan'", StringComparison.Ordinal) ? 2 : 0);
        var (command, _) = Create(runner, new StringConsole());

        var exit = await command.ExecuteAsync(["restore", "--remote", "--yes"], CancellationToken.None);

        Assert.Equal(2, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith("'go'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_moment_that_is_no_moment_is_refused_before_the_box_is_asked()
    {
        var runner = App(OnTheBox);
        var console = new StringConsole();
        var (command, _) = Create(runner, console);

        var exit = await command.ExecuteAsync(["restore", "--remote", "--at", "yesterday'; rm -rf /", "--yes"], CancellationToken.None);

        Assert.Equal(2, exit);
        Assert.Contains("is not a moment", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "ssh");
    }

    [Theory]
    [InlineData(null, "-")]
    [InlineData("2026-12-03T09:15:00.750Z", "2026-12-03T09:15:00Z")]
    [InlineData("2026-12-03T10:15:00+01:00", "2026-12-03T09:15:00Z")]
    public void The_box_takes_a_moment_in_utc_to_the_second(string? at, string box)
    {
        DateTimeOffset? moment = at is null ? null : DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture);

        var said = PostgresBox.Moment(moment);

        Assert.Equal(box, said);
    }

    [Theory]
    [InlineData("backup")]
    [InlineData("backups")]
    public async Task Setup_applies_to_a_remote_backup_only(string verb)
    {
        var console = new StringConsole();
        var (command, _) = Create(new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(verb == "backup" ? [verb, "--setup"] : [verb, "--remote", "--setup"], CancellationToken.None);

        Assert.NotEqual(0, exit);
        Assert.Contains("--setup only applies", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("provider=postgres server=pg-rask database=billing", true)]
    [InlineData("noise\nprovider=postgres server=pg-rask database=billing\n", true)]
    [InlineData("provider=sqlserver server=mssql-tracker database=tracker", true)]
    [InlineData("provider=postgres server=pg rask database=billing", false)]
    [InlineData("provider=postgres server=pg-rask database=es'zaf", false)]
    [InlineData("provider=oracle server=x database=y", false)]
    [InlineData("", false)]
    public void Where_is_read_only_from_a_line_of_plain_tokens(string output, bool parsed)
    {
        Assert.Equal(parsed, BoxDatabase.TryParse(output, out _));
    }

    [Fact]
    public void The_box_script_ships_with_the_cli_and_fits_one_ssh_command_with_itself_inside()
    {
        var box = new PostgresBox(new StringConsole(), new FakeProcessRunner(), new FakeFileSystem(), "deploy@box",
            new BoxDatabase("postgres", "pg-rask", "billing"), static _ => null);

        var rendered = box.Render(withScript: true);

        Assert.Contains("pg_basebackup", rendered, StringComparison.Ordinal);
        Assert.True(rendered.Length < BoxScript.MaxLength - 4096, $"{rendered.Length} bytes");
    }

    [Fact]
    public void Scp_keeps_the_owner_only_mode_and_takes_the_port()
    {
        var args = PostgresBox.ScpArguments(SshTarget.Parse("deploy@box:2222"), "/tmp/x.env", ".rask-pg-backup-0.env");

        Assert.Equal(["-q", "-p", "-o", "BatchMode=yes", "-o", "ConnectTimeout=10", "-P", "2222", "--", "/tmp/x.env", "deploy@box:.rask-pg-backup-0.env"], args);
    }
}
