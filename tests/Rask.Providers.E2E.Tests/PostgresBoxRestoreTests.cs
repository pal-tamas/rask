using Testcontainers.PostgreSql;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// <c>rask db restore --remote [--at]</c> and a deploy's backup and rehearsal copy on PostgreSQL: <c>pg-backup.sh</c>'s
/// restore, copy and drop-copy steps against a real server of their own, run as root as the CLI runs them. A restore
/// replays the box's newest base backup through the archived WAL in a throwaway server of the same image, takes the app's
/// database out of it into a new database beside it, checks it and swaps it in — the one it replaced kept, its owner, its
/// grants and its settings carried over. <c>--at</c> stops between two writes. A name that is no copy of the database is
/// refused before any DROP or rename.
/// </summary>
/// <remarks>
/// A server of each fact's own (archiving, restarts and renames must not reach the other facts or the other PostgreSQL leg
/// on the runner): every name the steps make carries the server's id. Needs Linux, Docker and a passwordless sudo: the
/// GitHub runner has all three; elsewhere the facts skip.
/// </remarks>
public sealed class PostgresBoxRestoreTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rask-pg-restore-" + Guid.NewGuid().ToString("N")[..12]);
    private PostgreSqlContainer? _server;
    private string _id = "";
    private string? _skip = "not started";

    private string Backup => Path.Combine(_root, "backup");

    public async ValueTask InitializeAsync()
    {
        _skip = await BoxScripts.SkipReasonAsync();
        if (_skip is not null)
        {
            return;
        }

        Directory.CreateDirectory(Backup);
        Directory.CreateDirectory(Path.Combine(_root, "destination"));
        await File.WriteAllTextAsync(Path.Combine(_root, "env"), $"BACKUP_URL={Path.Combine(_root, "destination")}\nHEARTBEAT_URL=http://127.0.0.1:9/\nDATABASES=\"shop\"\n");
        _server = new PostgreSqlBuilder(ProviderServer.PostgresImage)
            .WithDatabase("postgres")
            .WithBindMount(Backup, "/backup")
            .WithCommand("-c", "fsync=on", "-c", "full_page_writes=on")
            .Build();
        await _server.StartAsync();
        _id = _server.Id[..12];
        await Psql("postgres", "CREATE ROLE shop_app LOGIN PASSWORD 'x'; CREATE ROLE reader LOGIN PASSWORD 'y';");
        await Psql("postgres", "CREATE DATABASE shop OWNER shop_app;"); // one -c string is one transaction, which CREATE DATABASE refuses
        await Psql("postgres", "REVOKE ALL ON DATABASE shop FROM PUBLIC; GRANT CONNECT ON DATABASE shop TO reader; ALTER DATABASE shop SET timezone = 'Europe/Budapest';");
        await Psql("shop", "SET ROLE shop_app; CREATE TABLE shops (id int PRIMARY KEY, name text NOT NULL);"
                           + "CREATE TABLE orders (id int PRIMARY KEY, shop_id int NOT NULL REFERENCES shops (id));"
                           + "INSERT INTO shops VALUES (1, 'first'); INSERT INTO orders VALUES (1, 1), (2, 1);");
    }

    public async ValueTask DisposeAsync()
    {
        if (_id.Length > 0)
        {
            var left = await BoxScripts.RunAsync("docker", ["ps", "-aq", "--filter", $"name=rask-pitr-{_id}-"]);
            foreach (var container in left.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                await BoxScripts.RunAsync("docker", ["rm", "-f", "-v", container]);
            }
        }

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        if (Directory.Exists(_root))
        {
            await BoxScripts.RunAsync("sudo", ["-n", "rm", "-rf", _root]);
        }
    }

    [Fact]
    public async Task A_restore_replays_the_newest_base_backup_and_the_wal_beside_the_database_and_swaps_it_in_keeping_the_old_one()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        await ArchivingWithABaseBackup();
        await Psql("shop", "INSERT INTO orders VALUES (3, 1)"); // after the base backup: only the archived WAL holds it

        var plan = await Step("restore", "shop", "-", "plan");

        Assert.True(plan.Exit == 0, plan.Output);
        Assert.Contains("restored beside shop as shop_restore_", plan.Output, StringComparison.Ordinal);
        Assert.Equal("0", await Psql("postgres", "SELECT count(*) FROM pg_database WHERE datname LIKE 'shop\\_%'"));

        var restored = await Step("restore", "shop", "-", "go");

        Assert.True(restored.Exit == 0, restored.Output);
        Assert.Contains("public.orders|3", restored.Output, StringComparison.Ordinal);
        Assert.Contains("Restored shop to the newest archived moment.", restored.Output, StringComparison.Ordinal);
        Assert.Equal("3", await Psql("shop", "SELECT count(*) FROM orders"));
        Assert.Matches("^shop_before_[0-9]{14}$", await Psql("postgres", "SELECT string_agg(datname, ',') FROM pg_database WHERE datname LIKE 'shop\\_%'"));
        Assert.Equal("shop_app|shop_app", await Psql("shop", "SELECT pg_get_userbyid(d.datdba) || '|' || string_agg(DISTINCT t.tableowner, ',') FROM pg_database d, pg_tables t WHERE d.datname = 'shop' AND t.schemaname = 'public' GROUP BY d.datdba"));
        Assert.Equal("true|false", await Psql("postgres", "SELECT has_database_privilege('reader', 'shop', 'CONNECT') || '|' || has_database_privilege('public', 'shop', 'CONNECT')"));
        Assert.Equal("Europe/Budapest", await Psql("shop", "SHOW timezone"));
        Assert.Equal("0", await Psql("shop", "SELECT count(*) FROM pg_extension WHERE extname = 'amcheck'"));
        Assert.Equal("", (await BoxScripts.RunAsync("docker", ["ps", "-aq", "--filter", $"name=rask-pitr-{_id}-"])).Output.Trim());
        Assert.DoesNotContain(await BoxScripts.SudoFilesAsync(Path.Combine(Backup, "restore")), static f => f.Contains("/pitr-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_restore_to_a_moment_between_two_writes_keeps_the_earlier_and_not_the_later()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        await ArchivingWithABaseBackup();
        await Psql("shop", "INSERT INTO orders VALUES (10, 1)");
        await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken);
        var moment = await Psql("shop", "SELECT to_char(now() AT TIME ZONE 'UTC', 'YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"')");
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        await Psql("shop", "INSERT INTO orders VALUES (11, 1)");

        var restored = await Step("restore", "shop", moment, "go");

        Assert.True(restored.Exit == 0, restored.Output);
        Assert.Contains("recovery stopping before commit", restored.Output, StringComparison.Ordinal);
        Assert.Contains($"Restored shop to {moment}.", restored.Output, StringComparison.Ordinal);
        Assert.Equal("1,2,10", await Psql("shop", "SELECT string_agg(id::text, ',' ORDER BY id) FROM orders"));
        var before = await Psql("postgres", "SELECT datname FROM pg_database WHERE datname LIKE 'shop\\_before\\_%'");
        Assert.Equal("1,2,10,11", await Psql(before, "SELECT string_agg(id::text, ',' ORDER BY id) FROM orders"));
    }

    [Fact]
    public async Task A_moment_before_every_base_backup_on_the_box_is_refused_and_nothing_changes()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        await ArchivingWithABaseBackup();

        var refused = await Step("restore", "shop", "2020-01-01T00:00:00Z", "go");

        Assert.Equal(2, refused.Exit);
        Assert.Contains("no base backup on the box ended before 2020-01-01T00:00:00Z", refused.Output, StringComparison.Ordinal);
        Assert.Equal("0", await Psql("postgres", "SELECT count(*) FROM pg_database WHERE datname LIKE 'shop\\_%'"));
    }

    [Theory]
    [InlineData("drop-copy", "shop", "shop", "is no copy of shop backups make: refused")]
    [InlineData("drop-copy", "shop", "postgres", "is no copy of shop backups make: refused")]
    [InlineData("drop-copy", "shop", "other_restore_20261215101500", "is no copy of shop backups make: refused")]
    [InlineData("drop-copy", "shop", "shop_restore_2026", "is no copy of shop backups make: refused")]
    [InlineData("restore", "shop; DROP DATABASE shop", "-", "no database name backups handle")]
    [InlineData("restore", "shop", "2026-12-15 10:00'; DROP DATABASE shop; --", "is no moment")]
    [InlineData("copy", "shop\"; DROP DATABASE shop; --", "", "no database name backups handle")]
    public async Task A_name_or_a_moment_that_is_not_plainly_one_is_refused_and_production_is_untouched(string step, string db, string argument, string refusal)
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");

        var refused = step switch
        {
            "restore" => await Step(step, db, argument, "go"),
            "copy" => await Step(step, db),
            _ => await Step(step, db, argument),
        };

        Assert.Equal(2, refused.Exit);
        Assert.Contains(refusal, refused.Output, StringComparison.Ordinal);
        Assert.Equal("2", await Psql("shop", "SELECT count(*) FROM orders"));
        Assert.Equal("1", await Psql("postgres", "SELECT count(*) FROM pg_database WHERE datname = 'postgres'"));
    }

    [Fact]
    public async Task Before_a_deploy_migrates_the_box_takes_a_checked_dump_then_a_fresh_copy_the_app_owns_and_drops_it_after()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");

        var dump = await Step("dump", "shop", "copy", "pre-deploy");
        var copy = await Step("copy", "shop");

        Assert.True(dump.Exit == 0, dump.Output);
        Assert.Contains("_pre-deploy.dump", dump.Output, StringComparison.Ordinal);
        Assert.Contains(await BoxScripts.SudoFilesAsync(Path.Combine(_root, "destination")), static f => f.EndsWith("_pre-deploy.dump", StringComparison.Ordinal));
        Assert.True(copy.Exit == 0, copy.Output);
        var name = copy.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[^1];
        Assert.Matches("^shop_rehearsal_[0-9]{14}$", name);
        Assert.Equal("2|shop_app", await Psql(name, "SELECT (SELECT count(*) FROM orders) || '|' || string_agg(DISTINCT tableowner, ',') FROM pg_tables WHERE schemaname = 'public'"));

        var dropped = await Step("drop-copy", "shop", name);

        Assert.True(dropped.Exit == 0, dropped.Output);
        Assert.Contains($"Dropped {name}.", dropped.Output, StringComparison.Ordinal);
        Assert.Equal("0", await Psql("postgres", $"SELECT count(*) FROM pg_database WHERE datname = '{name}'"));
        Assert.Equal("2", await Psql("shop", "SELECT count(*) FROM orders"));
    }

    // The server archiving (setup restarts it), and a base backup of it taken.
    private async Task ArchivingWithABaseBackup()
    {
        var setup = await Step("setup", "shop", "yes", "-");
        Assert.True(setup.Exit == 0, setup.Output);
        var taken = await Step("base");
        Assert.True(taken.Exit == 0, taken.Output);
    }

    // The script as the CLI renders it: its settings first, every value single-quoted.
    private Task<(int Exit, string Output)> Step(string step, params string[] arguments) =>
        BoxScripts.StepAsync("pg-backup.sh", "pg-backup", new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["server"] = _id,
            ["root"] = Backup,
            ["envfile"] = Path.Combine(_root, "env"),
            ["installed"] = Path.Combine(_root, "installed.sh"),
            ["cronfile"] = Path.Combine(_root, "cron"),
            ["log"] = Path.Combine(_root, "log"),
            ["script_b64"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(BoxScripts.Text("pg-backup.sh"))),
        }, step, arguments);

    private Task<string> Psql(string database, string sql) => BoxScripts.PsqlAsync(_id, database, sql);
}
