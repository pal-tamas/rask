using System.Text;
using Testcontainers.PostgreSql;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// <c>rask db rehearse</c>'s PostgreSQL box script (<c>src/Rask.Cli/Rehearsal/rehearse-postgres.sh</c>) against a real
/// server of its own, run as root as the CLI runs it: what production's history lacks; a fresh copy of production by
/// <c>pg_dump | pg_restore</c> — owned by the app's role, its queued outbox held, a stale copy swept first; the counts, the
/// checks and the newest row's moment compared before → after a migration; and the copy gone at the cleanup. The steps that
/// start the release's image (start, again, query) need an app; the box drill proves them.
/// </summary>
public sealed class PostgresRehearseTests : IAsyncLifetime
{
    private const string Applied = "20261214090000_Init";
    private const string Pending = "20261215100000_AddRefunds";
    private const string Copy = "shop_rehearsal_2_1";

    private readonly string _home = Path.Combine(Path.GetTempPath(), "rask-pg-rehearse-" + Guid.NewGuid().ToString("N")[..12]);
    private PostgreSqlContainer? _server;
    private string _id = "";
    private string? _skip = "not started";

    public async ValueTask InitializeAsync()
    {
        _skip = await BoxScripts.SkipReasonAsync();
        if (_skip is not null)
        {
            return;
        }

        Directory.CreateDirectory(_home);
        _server = new PostgreSqlBuilder(ProviderServer.PostgresImage).WithDatabase("postgres").Build();
        await _server.StartAsync();
        _id = _server.Id[..12];
        await Psql("postgres", "CREATE ROLE shop_app LOGIN PASSWORD 'x';");
        await Psql("postgres", "CREATE DATABASE shop OWNER shop_app;"); // one -c string is one transaction, which CREATE DATABASE refuses
        await Psql("shop", "SET ROLE shop_app;"
            + "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" varchar(150) PRIMARY KEY, \"ProductVersion\" varchar(32) NOT NULL);"
            + $"INSERT INTO \"__EFMigrationsHistory\" VALUES ('{Applied}', '11.0.0');"
            + "CREATE TABLE outbox_messages (id uuid PRIMARY KEY, handler text, processed_at timestamptz, claimed_until timestamptz, claim_token uuid);"
            + "INSERT INTO outbox_messages VALUES (gen_random_uuid(), 'Send', NULL, NULL, NULL), (gen_random_uuid(), 'Send', NULL, NULL, NULL), (gen_random_uuid(), 'Send', now(), NULL, NULL);"
            + "CREATE TABLE refunds (id int PRIMARY KEY); INSERT INTO refunds VALUES (1), (2);"
            + "CREATE TABLE stations (id int PRIMARY KEY); INSERT INTO stations VALUES (1), (2), (3);"
            + "CREATE TABLE transactions (id int PRIMARY KEY, date_time timestamp NOT NULL);"
            + "INSERT INTO transactions VALUES (1, (now() AT TIME ZONE 'Europe/Budapest') - interval '2 hours'), (2, (now() AT TIME ZONE 'Europe/Budapest') - interval '1 hour');");
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    [Fact]
    public async Task Pending_names_only_the_migrations_productions_history_lacks()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");

        var pending = await Step("pending", Applied, Pending);

        Assert.True(pending.Exit == 0, pending.Output);
        Assert.Equal(Pending, pending.Output.Trim());
    }

    [Fact]
    public async Task A_fresh_copy_is_the_apps_with_its_outbox_held_and_a_stale_copy_swept_first()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        await Psql("postgres", "CREATE DATABASE shop_rehearsal_1_1");

        var restore = await Step("restore", Copy);

        Assert.True(restore.Exit == 0, restore.Output);
        Assert.Contains("a stale rehearsal copy dropped first: shop_rehearsal_1_1", restore.Output, StringComparison.Ordinal);
        Assert.Contains("2 unprocessed outbox messages held in the copy", restore.Output, StringComparison.Ordinal);
        Assert.Equal(Copy, await Psql("postgres", "SELECT string_agg(datname, ',') FROM pg_database WHERE datname LIKE 'shop_rehearsal%'"));
        Assert.Equal("shop_app", await Psql(Copy, "SELECT string_agg(DISTINCT tableowner, ',') FROM pg_tables WHERE schemaname = 'public'"));
        Assert.Equal("2", await Psql(Copy, "SELECT count(*) FROM outbox_messages WHERE claimed_until >= '9999-01-01'"));
        Assert.Equal("0", await Psql("shop", "SELECT count(*) FROM outbox_messages WHERE claimed_until IS NOT NULL"));
        Assert.StartsWith("rask rehearsal ", await Psql("postgres", $"SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = '{Copy}'"), StringComparison.Ordinal);

        var cleanup = await Step("cleanup", Copy, "none");

        Assert.True(cleanup.Exit == 0, cleanup.Output);
        Assert.Contains($"[{Copy}] dropped: gone", cleanup.Output, StringComparison.Ordinal);
        Assert.Equal("", await Psql("postgres", "SELECT string_agg(datname, ',') FROM pg_database WHERE datname LIKE 'shop_rehearsal%'"));
    }

    [Fact]
    public async Task A_migration_that_changes_only_what_it_declares_passes_and_one_that_changes_more_fails()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        Assert.Equal(0, (await Step("restore", Copy)).Exit);
        Assert.Equal(0, (await Step("snapshot", Copy, "before")).Exit);

        // The snapshots are this server's own: another server on the host (a second CI leg, a staging PostgreSQL) with a
        // copy of the same name keeps apart - shared, its "before" made this verify see the row move by -1 min.
        var mine = $"/var/tmp/shop-rehearsal/{_id}-{Copy}/";
        Assert.Contains(mine + "before.newest", await BoxScripts.SudoFilesAsync("/var/tmp/shop-rehearsal"));

        // What the release's migration does to the copy: its history row, and rows in the table it declares.
        await Psql(Copy, $"INSERT INTO \"__EFMigrationsHistory\" VALUES ('{Pending}', '11.0.0'); INSERT INTO refunds VALUES (3);");
        var passed = await Step("verify", Copy, Applied, Pending);

        Assert.True(passed.Exit == 0, passed.Output);
        Assert.Contains("all 2 applied", passed.Output, StringComparison.Ordinal);
        Assert.Contains("public.refunds 2 -> 3 (declared by a migration)", passed.Output, StringComparison.Ordinal);
        Assert.Contains("public.__EFMigrationsHistory 1 -> 2 (the host's own)", passed.Output, StringComparison.Ordinal);
        Assert.Contains("totals unchanged (3 -> 3)", passed.Output, StringComparison.Ordinal);
        Assert.Contains("moved 0 min (expected 0)", passed.Output, StringComparison.Ordinal);

        await Psql(Copy, "DELETE FROM stations WHERE id = 3; UPDATE transactions SET date_time = date_time + interval '3 hours' WHERE id = 2;");
        var failed = await Step("verify", Copy, Applied, Pending);

        Assert.Equal(1, failed.Exit);
        Assert.Contains("!! public.stations 3 -> 2", failed.Output, StringComparison.Ordinal);
        Assert.Contains("!! totals changed", failed.Output, StringComparison.Ordinal);
        Assert.Contains("!! moved 180 min, not 0", failed.Output, StringComparison.Ordinal);

        Assert.Equal(0, (await Step("cleanup", Copy, "none")).Exit);
        Assert.DoesNotContain(await BoxScripts.SudoFilesAsync("/var/tmp/shop-rehearsal"), f => f.StartsWith(mine, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_migration_missing_from_the_copys_history_fails_the_verification()
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");
        Assert.Equal(0, (await Step("restore", Copy)).Exit);
        Assert.Equal(0, (await Step("snapshot", Copy, "before")).Exit);

        var failed = await Step("verify", Copy, Applied, Pending);

        Assert.Equal(1, failed.Exit);
        Assert.Contains($"!! not applied: {Pending}", failed.Output, StringComparison.Ordinal);
        Assert.Equal(0, (await Step("cleanup", Copy, "none")).Exit);
    }

    [Theory]
    [InlineData("restore", "shop")]
    [InlineData("cleanup", "shop")]
    [InlineData("restore", "shop_rehearsal_x_1")]
    public async Task A_name_that_is_no_rehearsal_copy_is_refused_and_production_is_untouched(string step, string name)
    {
        Assert.SkipUnless(_skip is null, _skip ?? "");

        var refused = step == "cleanup" ? await Step(step, name, "none") : await Step(step, name);

        Assert.Equal(2, refused.Exit);
        Assert.Contains("is no rehearsal copy's name: refused", refused.Output, StringComparison.Ordinal);
        Assert.Equal("1", await Psql("postgres", "SELECT count(*) FROM pg_database WHERE datname = 'shop'"));
    }

    private Task<(int Exit, string Output)> Step(string step, params string[] arguments) =>
        BoxScripts.StepAsync("rehearse-postgres.sh", "rehearse", new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["db"] = "shop",
            ["home"] = _home,
            ["server"] = _id,
            ["network"] = "bridge",
            ["port"] = "8080",
            ["memory"] = "1g",
            ["cpus"] = "1",
            ["moving"] = "public\\.jobs|public\\.outbox_messages|public\\.__EFMigrationsHistory",
            ["newest_table"] = "\"public\".\"transactions\"",
            ["newest_column"] = "date_time",
            ["newest_zone"] = "Europe/Budapest",
            ["await_outbox"] = Array.Empty<string>(),
            ["env_lines"] = "",
            ["key_env"] = "",
            ["check_names"] = new[] { "totals" },
            ["check_sql"] = new[] { Convert.ToBase64String(Encoding.UTF8.GetBytes("-- rehearsal: same\nSELECT count(*) FROM stations")) },
            ["check_rule"] = new[] { "same" },
            ["query_path"] = "",
            ["query_sql"] = "",
            ["query_token"] = "none",
            ["query_prefix"] = "",
            ["query_expect"] = "200",
            ["declared"] = new[] { "public.refunds" },
        }, step, arguments);

    private Task<string> Psql(string database, string sql) => BoxScripts.PsqlAsync(_id, database, sql);
}
