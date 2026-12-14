using System.Diagnostics;
using System.Text;
using Testcontainers.PostgreSql;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// The box's PostgreSQL backups (<c>src/Rask.Cli/Rehearsal/pg-backup.sh</c>) against a real server of their own: the
/// script run as root (sudo, as the CLI runs it over ssh) on this machine, the server a container whose <c>/backup</c> is
/// a directory here, and a directory as the destination. Setup turns the archiving on (ALTER SYSTEM, a restart); a dump, a
/// base backup and the archived WAL reach the destination; a verification restores the newest dump beside the database,
/// checks it and drops it — and says so when a constraint was never checked or the dump is damaged.
/// </summary>
/// <remarks>
/// A server of each fact's own, apart from the run's shared one (its archiving and restarts must not reach the other
/// facts). Needs Linux, Docker and a passwordless sudo: the GitHub runner has all three; elsewhere the facts skip.
/// </remarks>
public sealed class PostgresBoxBackupTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rask-pg-box-" + Guid.NewGuid().ToString("N")[..12]);
    private PostgreSqlContainer? _server;
    private string _id = "";
    private string? _skip = "not started";

    private string Backup => Path.Combine(_root, "backup");

    private string Destination => Path.Combine(_root, "destination");

    public async ValueTask InitializeAsync()
    {
        _skip = !Postgres.Available ? Postgres.SkipReason
            : !OperatingSystem.IsLinux() ? "the box script is Linux's (GNU find, stat, df)"
            : (await Run("sudo", ["-n", "true"])).Exit != 0 ? "needs a passwordless sudo, as the box's root steps do"
            : null;
        if (_skip is not null)
        {
            return;
        }

        Directory.CreateDirectory(Backup);
        Directory.CreateDirectory(Destination);
        await File.WriteAllTextAsync(Path.Combine(_root, "env"), $"BACKUP_URL={Destination}\nHEARTBEAT_URL=http://127.0.0.1:9/\nDATABASES=\"rask\"\n");
        // Testcontainers turns fsync and full_page_writes off for speed; a backup's doctor rightly refuses that, so they are
        // put back on (the last -c wins).
        _server = new PostgreSqlBuilder(ProviderServer.PostgresImage)
            .WithDatabase("rask")
            .WithBindMount(Backup, "/backup")
            .WithCommand("-c", "fsync=on", "-c", "full_page_writes=on")
            .Build();
        await _server.StartAsync();
        _id = _server.Id[..12];
        await Psql("CREATE TABLE shops (id int PRIMARY KEY, name text NOT NULL);"
                   + "CREATE TABLE orders (id int PRIMARY KEY, shop_id int NOT NULL REFERENCES shops (id));"
                   + "INSERT INTO shops VALUES (1, 'first'); INSERT INTO orders VALUES (1, 1), (2, 1);");
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        if (Directory.Exists(_root))
        {
            await Run("sudo", ["-n", "rm", "-rf", _root]);
        }
    }

    [Fact]
    public async Task Setup_turns_the_archiving_on_and_the_backups_reach_the_destination_and_restore_whole()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");

        var before = await Step("doctor");
        Assert.Equal(1, before.Exit);
        Assert.Contains("!! archive_mode = 'off'", before.Output, StringComparison.Ordinal);

        var setup = await Step("setup", "rask", "yes", "-");
        Assert.True(setup.Exit == 0, setup.Output);
        Assert.Contains("restarting", setup.Output, StringComparison.Ordinal);
        Assert.Equal("on", (await Psql("SHOW archive_mode")).Trim());
        var installed = await SudoFiles(_root);
        Assert.Contains(installed, static f => f.EndsWith("/installed.sh", StringComparison.Ordinal));
        Assert.Contains(installed, static f => f.EndsWith("/cron", StringComparison.Ordinal));

        var dump = await Step("dump", "rask", "copy", "pre-deploy");
        Assert.True(dump.Exit == 0, dump.Output);
        Assert.Contains("Backed up rask to " + Destination + "/rask/", dump.Output, StringComparison.Ordinal);

        var taken = await Step("base");
        Assert.True(taken.Exit == 0, taken.Output);
        await Psql("INSERT INTO orders VALUES (3, 1); SELECT pg_switch_wal();");
        await WaitArchived();
        var ship = await Step("ship");
        Assert.True(ship.Exit == 0, ship.Output);

        var sent = await SudoFiles(Destination);
        Assert.Contains(sent, static f => f.Contains("/rask/", StringComparison.Ordinal) && f.EndsWith("_pre-deploy.dump", StringComparison.Ordinal));
        Assert.Contains(sent, f => f.Contains($"/postgres-{_id}/base/", StringComparison.Ordinal) && f.EndsWith("/base.json", StringComparison.Ordinal));
        Assert.Contains(sent, f => f.Contains($"/postgres-{_id}/wal/", StringComparison.Ordinal) && f.EndsWith(".zst", StringComparison.Ordinal));
        Assert.DoesNotContain(await SudoFiles(Backup), static f => f.EndsWith(".unsent", StringComparison.Ordinal));

        var verify = await Step("verify", "rask", "-");
        Assert.True(verify.Exit == 0, verify.Output);
        Assert.Contains("public.orders|2", verify.Output, StringComparison.Ordinal);
        Assert.Contains("The newest backup restores whole.", verify.Output, StringComparison.Ordinal);
        Assert.Equal("0", await Copies());

        var after = await Step("doctor");
        Assert.True(after.Exit == 0, after.Output);
    }

    [Fact]
    public async Task A_constraint_no_row_was_checked_against_fails_the_verification_and_nothing_is_left()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        await Psql("ALTER TABLE orders DROP CONSTRAINT orders_shop_id_fkey; INSERT INTO orders VALUES (10, 42);"
                   + "ALTER TABLE orders ADD CONSTRAINT orders_shop_id_fkey FOREIGN KEY (shop_id) REFERENCES shops (id) NOT VALID;");
        Assert.Equal(0, (await Step("dump", "rask", "full", "-")).Exit);

        var verify = await Step("verify", "rask", "-");

        Assert.Equal(1, verify.Exit);
        Assert.Contains("!! constraints no row was checked against: orders orders_shop_id_fkey", verify.Output, StringComparison.Ordinal);
        Assert.Contains("does NOT restore whole", verify.Output, StringComparison.Ordinal);
        Assert.Equal("0", await Copies());
    }

    [Fact]
    public async Task A_damaged_dump_does_not_restore_and_nothing_is_left()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        Assert.Equal(0, (await Step("dump", "rask", "full", "-")).Exit);
        foreach (var dump in (await SudoFiles(_root)).Where(static f => f.EndsWith(".dump", StringComparison.Ordinal)))
        {
            await Run("sudo", ["-n", "truncate", "-s", "2048", dump]);
        }

        var verify = await Step("verify", "rask", "-");

        Assert.Equal(1, verify.Exit);
        Assert.Contains("does NOT restore whole", verify.Output, StringComparison.Ordinal);
        Assert.Equal("0", await Copies());
    }

    [Fact]
    public async Task A_database_name_that_is_not_plain_is_refused_before_anything_runs()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");

        var refused = await Step("dump", "rask; DROP DATABASE rask", "full", "-");

        Assert.Equal(2, refused.Exit);
        Assert.Contains("no database name backups handle", refused.Output, StringComparison.Ordinal);
    }

    // The script as the CLI renders it: its settings first, every value single-quoted.
    private async Task<(int Exit, string Output)> Step(string step, params string[] arguments)
    {
        var script = await File.ReadAllTextAsync(Path.Combine(RepositoryRoot(), "src", "Rask.Cli", "Rehearsal", "pg-backup.sh"));
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["server"] = _id,
            ["root"] = Backup,
            ["envfile"] = Path.Combine(_root, "env"),
            ["installed"] = Path.Combine(_root, "installed.sh"),
            ["cronfile"] = Path.Combine(_root, "cron"),
            ["log"] = Path.Combine(_root, "log"),
            ["script_b64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(script)),
        };
        var rendered = new StringBuilder("#!/usr/bin/env bash\n");
        foreach (var (key, value) in settings)
        {
            rendered.Append(key).Append("='").Append(value.Replace("'", "'\\''", StringComparison.Ordinal)).Append("'\n");
        }

        return await Run("sudo", ["-n", "bash", "-c", rendered.Append(script).ToString(), "pg-backup", step, .. arguments]);
    }

    private async Task<string> Psql(string sql)
    {
        var (exit, output) = await Run("docker", ["exec", _id, "psql", "-U", "postgres", "-d", "rask", "-X", "-q", "-At", "-v", "ON_ERROR_STOP=1", "-c", sql]);
        Assert.True(exit == 0, output);
        return output;
    }

    private async Task<string> Copies() => (await Psql("SELECT count(*) FROM pg_database WHERE datname LIKE 'rask_verify_%'")).Trim();

    private async Task WaitArchived()
    {
        for (var i = 0; i < 60 && (await Psql("SELECT archived_count FROM pg_stat_archiver")).Trim() == "0"; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    private static async Task<IReadOnlyList<string>> SudoFiles(string directory) =>
        (await Run("sudo", ["-n", "find", directory, "-type", "f"])).Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static async Task<(int Exit, string Output)> Run(string file, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start " + file);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output + await error);
    }

    private static string RepositoryRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Rask.slnx")))
        {
            root = root.Parent;
        }

        return root?.FullName ?? throw new InvalidOperationException("No Rask.slnx above " + AppContext.BaseDirectory);
    }
}
