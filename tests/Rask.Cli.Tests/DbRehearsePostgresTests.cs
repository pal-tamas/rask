using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Tests;

/// <summary>
/// <c>rask db rehearse</c> for a release on PostgreSQL: its own migrations say the provider (Npgsql's model in their
/// <c>*.Designer.cs</c>), the running app says where production's database is (<c>rask db where</c>), and the steps are
/// <c>rehearse-postgres.sh</c>'s — the same names, arguments and report as SQL Server's. A release whose production is on
/// another provider is a cutover, refused here; a release on SQL Server goes exactly as before, with no question asked.
/// </summary>
public sealed class DbRehearsePostgresTests
{
    private const string First = "20261214090000_Init";
    private const string Second = "20261215100000_AddRefunds";
    private const string Where = "provider=postgres server=pg-rask database=billing";

    private static readonly string[] Steps = ["restore", "snapshot", "start", "verify", "again", "query", "cleanup"];

    private static FakeFileSystem Release(string deployJson = """{"host":"deploy@box","name":"billing"}""", string model = "NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);")
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", deployJson);
        fs.Seed($"/proj/Billing/DomainMigrations/{First}.Designer.cs", $"[Migration(\"{First}\")]\npartial class Init {{ void Build() {{ {model} }} }}");
        fs.Seed($"/proj/Billing/DomainMigrations/{First}.cs", "partial class Init;");
        fs.Seed($"/proj/Billing/DomainMigrations/{Second}.Designer.cs", $"[Migration(\"{Second}\")]\npartial class AddRefunds {{ void Build() {{ {model} }} }}");
        fs.Seed($"/proj/Billing/DomainMigrations/{Second}.cs", "// Rehearsal: rows change in public.refunds\n// Rehearsal: runs again\npartial class AddRefunds;");
        return fs;
    }

    private static DbCommand Create(FakeFileSystem fs, FakeProcessRunner runner, StringConsole console) =>
        new(console, fs, runner, "/proj") { ReadEnvironment = name => name == "GITHUB_RUN_ID" ? "7" : null };

    private static string? StepOf(ProcessInvocation invocation) =>
        invocation.FileName == "ssh" ? Steps.FirstOrDefault(step => invocation.Arguments[^1].Contains($" rehearse '{step}'", StringComparison.Ordinal)) : null;

    // The box, and production's running app answering where its database is (or not running when where is null).
    private static FakeProcessRunner Box(string? where = Where, Func<string?, int>? step = null) => new()
    {
        CaptureHandler = args =>
            args.Contains("ps") && args.Contains("label=rask.app=billing") ? new ProcessResult(0, where is null ? string.Empty : "billing-green\n", string.Empty)
            : args.Contains("{{json .Config.Entrypoint}}") ? new ProcessResult(0, """["dotnet","Billing.dll"]""" + "\n", string.Empty)
            : args.Contains("exec") ? new ProcessResult(0, where + "\n", string.Empty)
            : args[^1].Contains(" rehearse 'pending'", StringComparison.Ordinal) ? new ProcessResult(0, Second + "\n", string.Empty)
            : new ProcessResult(0, string.Empty, string.Empty),
        RunHandler = args => step?.Invoke(Steps.FirstOrDefault(s => args[^1].Contains($" rehearse '{s}'", StringComparison.Ordinal))) ?? 0,
    };

    [Fact]
    public async Task A_release_on_postgres_rehearses_with_the_postgres_script_on_the_server_the_app_names()
    {
        var runner = Box();
        var command = Create(Release(), runner, new StringConsole());

        var exit = await command.ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(0, exit);
        var exec = Assert.Single(runner.Invocations, static i => i.Arguments.Contains("exec"));
        Assert.Equal(["rask", "db", "where"], exec.Arguments.Skip(6));
        Assert.Equal(["restore", "snapshot", "start", "verify", "again", "query", "cleanup"], runner.Invocations.Select(StepOf).OfType<string>());
        var restore = Assert.Single(runner.Invocations, static i => StepOf(i) == "restore").Arguments[^1];
        Assert.Contains("pg_dump -Fc", restore, StringComparison.Ordinal);
        Assert.DoesNotContain("sqlcmd", restore, StringComparison.Ordinal);
        Assert.Contains("server='\\''pg-rask'\\''", restore, StringComparison.Ordinal);
        Assert.Contains("home='\\''/srv/postgres/billing'\\''", restore, StringComparison.Ordinal);
        Assert.EndsWith(" rehearse 'restore' 'billing_rehearsal_7_1'", restore, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pending_asks_the_postgres_history_and_hands_it_to_the_workflow()
    {
        var runner = Box();
        var console = new StringConsole();
        var command = Create(Release(), runner, console);

        var exit = await command.ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(Second, console.OutText.Trim());
        var asked = Assert.Single(runner.Invocations, static i => i.FileName == "ssh");
        Assert.Contains("\"__EFMigrationsHistory\"", asked.Arguments[^1], StringComparison.Ordinal);
        Assert.EndsWith($" rehearse 'pending' '{First}' '{Second}'", asked.Arguments[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_release_on_postgres_whose_production_is_on_sql_server_is_a_cutover_and_is_refused()
    {
        var runner = Box(where: "provider=sqlserver server=mssql-billing database=billing");
        var console = new StringConsole();
        var command = Create(Release(), runner, console);

        var exit = await command.ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("a provider cutover is not rehearsed here", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "ssh");
    }

    [Fact]
    public async Task Without_a_running_app_the_server_must_be_named_in_the_settings()
    {
        var runner = Box(where: null);
        var console = new StringConsole();
        var command = Create(Release(), runner, console);

        var exit = await command.ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("\"rehearsal\": { \"server\"", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "ssh");
    }

    [Fact]
    public async Task Without_a_running_app_the_settings_say_where_production_is()
    {
        var runner = Box(where: null);
        var command = Create(Release("""{"host":"deploy@box","name":"billing","rehearsal":{"server":"pg-rask","database":"billing"}}"""), runner, new StringConsole());

        var exit = await command.ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal(0, exit);
        var asked = Assert.Single(runner.Invocations, static i => i.FileName == "ssh");
        Assert.Contains("server='\\''pg-rask'\\''", asked.Arguments[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_step_on_postgres_stops_the_rehearsal_and_the_copy_is_still_removed()
    {
        var runner = Box(step: static step => step == "verify" ? 1 : 0);
        var command = Create(Release(), runner, new StringConsole());

        var exit = await command.ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Equal(["restore", "snapshot", "start", "verify", "cleanup"], runner.Invocations.Select(StepOf).OfType<string>());
    }

    [Fact]
    public async Task A_release_on_sql_server_asks_the_running_app_nothing()
    {
        var runner = Box();
        var command = Create(Release(model: "SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);"), runner, new StringConsole());

        await command.ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "docker");
        var asked = Assert.Single(runner.Invocations, static i => i.FileName == "ssh");
        Assert.Contains("sqlcmd", asked.Arguments[^1], StringComparison.Ordinal);
        Assert.Contains("server='\\''mssql-billing'\\''", asked.Arguments[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dry_run_on_postgres_touches_nothing()
    {
        var runner = Box();
        var command = Create(Release(), runner, new StringConsole());

        var exit = await command.ExecuteAsync(["rehearse", "--dry-run"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(runner.Invocations);
    }

    [Theory]
    [InlineData("NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);", true)]
    [InlineData("""modelBuilder.HasAnnotation("Npgsql:CollationDefinition:rask_text", "hu-HU,hu-HU,icu,False");""", true)]
    [InlineData("SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);", false)]
    [InlineData("", false)]
    public void The_releases_own_migrations_say_the_provider(string model, bool postgres)
    {
        var fs = Release(model: model);

        Assert.Equal(postgres ? RehearsalProvider.Postgres : RehearsalProvider.SqlServer, RehearsalSource.Provider(fs, "/proj", "Billing/DomainMigrations"));
    }

    [Fact]
    public void The_settings_reach_the_box_with_rasks_postgres_host_tables_the_newest_row_quoted_and_its_zone_by_iana()
    {
        var config = new DeployConfig
        {
            Rehearsal = new RehearsalSettings
            {
                Newest = new RehearsalNewest { Table = "public.transactions", Column = "date_time", TimeZone = "Central Europe Standard Time" },
                Moving = ["public.login_sessions"],
            },
        };
        Assert.True(RehearsalBox.TryResolve(config, "billing", RehearsalProvider.Postgres, new BoxDatabase("postgres", "pg-rask", "billing"), out var box, out _));

        var settings = MigrationRehearsal.Settings(box, new RehearsalRelease([], [], string.Empty), []).ToDictionary(static s => s.Key, static s => s.Value);

        Assert.Equal("\"public\".\"transactions\"", settings["newest_table"]);
        Assert.Equal("Europe/Budapest", settings["newest_zone"]);
        Assert.Equal("pg-rask", settings["server"]);
        Assert.Equal("billing", settings["db"]);
        Assert.Equal("/srv/postgres/billing", settings["home"]);
        Assert.StartsWith("public\\.jobs|public\\.outbox_messages|", (string)settings["moving"], StringComparison.Ordinal);
        Assert.Contains("|public\\.__EFMigrationsHistory|", (string)settings["moving"], StringComparison.Ordinal);
        Assert.EndsWith("|public\\.login_sessions", (string)settings["moving"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Europe/Budapest", "Europe/Budapest")]
    [InlineData("Central Europe Standard Time", "Europe/Budapest")]
    [InlineData("", "")]
    public void A_zone_reaches_postgres_by_its_iana_name(string zone, string iana)
    {
        Assert.Equal(iana, RehearsalBox.IanaZone(zone));
    }

    [Fact]
    public void An_iana_zone_is_a_setting_the_box_takes()
    {
        var config = new DeployConfig { Rehearsal = new RehearsalSettings { Newest = new RehearsalNewest { Table = "public.t", Column = "c", TimeZone = "Europe/Budapest" } } };

        Assert.True(RehearsalBox.TryResolve(config, "billing", out _, out var error), error);
    }

    [Fact]
    public void The_postgres_script_ships_inside_the_cli_and_holds_every_step()
    {
        var script = BoxScript.Load(MigrationRehearsal.ScriptFor(RehearsalProvider.Postgres));

        string[] cases = ["pending)", "restore)", "snapshot)", "start)", "verify)", "again)", "query)", "cleanup)"];
        Assert.All(cases, step => Assert.Contains(step, script, StringComparison.Ordinal));
        Assert.Equal("rehearse.sh", MigrationRehearsal.ScriptFor(RehearsalProvider.SqlServer));
    }
}
