using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
/// <c>rask db rehearse</c>, the edges of its command line and its configuration: what it refuses before any ssh,
/// how a release's sources and <c>.rask/rehearsal/checks</c> reach the box, and where a failing step stops it.
/// </summary>
public sealed class DbRehearseReleaseTests
{
    private const string Id = "20261201090000_Initial";
    private static readonly string[] Steps = ["restore", "snapshot", "start", "verify", "again", "query", "cleanup"];

    private static FakeFileSystem Release(string deployJson = """{"host":"deploy@box","name":"tracker"}""", string initial = "partial class Initial;")
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", deployJson);
        fs.Seed($"/proj/Tracker/Migrations/{Id}.Designer.cs", $"[Migration(\"{Id}\")]\npartial class Initial;");
        fs.Seed($"/proj/Tracker/Migrations/{Id}.cs", initial);
        return fs;
    }

    private static DbCommand Create(FakeFileSystem fs, FakeProcessRunner runner, StringConsole console, Dictionary<string, string>? environment = null) =>
        new(console, fs, runner, "/proj") { ReadEnvironment = name => environment?.GetValueOrDefault(name) };

    private static string? StepOf(ProcessInvocation invocation) =>
        invocation.FileName == "ssh" ? Steps.FirstOrDefault(step => invocation.Arguments[^1].Contains($" rehearse '{step}'", StringComparison.Ordinal)) : null;

    private static FakeProcessRunner Box(string pending = Id, Func<string?, int>? step = null, int dockerExit = 0) => new()
    {
        CaptureHandler = args => args[^1].Contains(" rehearse 'pending'", StringComparison.Ordinal)
            ? new ProcessResult(0, pending + "\n", string.Empty)
            : new ProcessResult(0, string.Empty, string.Empty),
        RunHandler = args => args.Contains("build") ? dockerExit : step?.Invoke(Steps.FirstOrDefault(s => args[^1].Contains($" rehearse '{s}'", StringComparison.Ordinal))) ?? 0,
    };

    [Fact]
    public async Task Without_a_host_nothing_runs()
    {
        var runner = Box();
        var console = new StringConsole();

        var exit = await Create(Release("""{"name":"tracker"}"""), runner, console).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains("No host to rehearse on", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task A_host_that_ssh_would_read_as_an_option_is_refused()
    {
        var runner = Box();

        var exit = await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse", "--host", "-oProxyCommand=x"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task An_app_without_a_name_is_refused()
    {
        var runner = Box();
        var console = new StringConsole();

        var exit = await Create(Release("""{"host":"deploy@box"}"""), runner, console).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains("names no app", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_given_on_the_command_line_wins_over_the_remembered_one()
    {
        var runner = Box();

        await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse", "--pending", "--host", "ops@other"], CancellationToken.None);

        Assert.Contains(Assert.Single(runner.Invocations).Arguments, static a => a.Contains("ops@other", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("12-0")]
    [InlineData("12-3-4")]
    [InlineData("12-x")]
    public async Task A_run_that_is_not_a_number_and_an_attempt_is_refused(string run)
    {
        var runner = Box();

        var exit = await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse", "--run", run], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task The_run_option_names_the_copy_with_its_attempt()
    {
        var runner = Box();

        await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse", "--run", "88-3"], CancellationToken.None);

        Assert.Contains(runner.Invocations, static i => StepOf(i) == "restore" && i.Arguments[^1].EndsWith(" 'tracker_rehearsal_88_3'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_a_run_option_or_github_the_copy_is_named_by_the_clock()
    {
        var runner = Box();

        var exit = await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, static i => StepOf(i) == "restore" && i.Arguments[^1].Contains(" 'tracker_rehearsal_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_github_run_id_that_is_no_number_is_refused_but_a_missing_attempt_is_the_first()
    {
        var bad = await Create(Release(), Box(), new StringConsole(), new() { ["GITHUB_RUN_ID"] = "7", ["GITHUB_RUN_ATTEMPT"] = "x" })
            .ExecuteAsync(["rehearse"], CancellationToken.None);
        var runner = Box();
        var first = await Create(Release(), runner, new StringConsole(), new() { ["GITHUB_RUN_ID"] = "7" }).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, bad);
        Assert.Equal(0, first);
        Assert.Contains(runner.Invocations, static i => StepOf(i) == "restore" && i.Arguments[^1].EndsWith(" 'tracker_rehearsal_7_1'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_dry_run_says_what_would_happen_and_touches_nothing()
    {
        var runner = Box();
        var console = new StringConsole();

        var exit = await Create(Release(), runner, console).ExecuteAsync(["rehearse", "--dry-run", "--run", "5"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("which of the 1 migrations production's [tracker] lacks", console.OutText, StringComparison.Ordinal);
        Assert.Contains("tracker-rehearsal:5-1", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pending_dry_run_does_not_mention_the_build()
    {
        var console = new StringConsole();

        await Create(Release(), Box(), console).ExecuteAsync(["rehearse", "--dry-run", "--pending"], CancellationToken.None);

        Assert.DoesNotContain("build", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_argument_and_an_option_of_another_action_are_refused()
    {
        var runner = Box();

        var argument = await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse", "extra"], CancellationToken.None);
        var option = await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse", "--output", "x"], CancellationToken.None);
        var run = await Create(Release(), runner, new StringConsole()).ExecuteAsync(["backup", "--run", "5"], CancellationToken.None);

        Assert.Equal([CliCommand.UsageExitCode, CliCommand.UsageExitCode, CliCommand.UsageExitCode], [argument, option, run]);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task A_checkout_without_migrations_has_nothing_to_rehearse()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"tracker"}""");
        fs.Seed($"/proj/Tracker/bin/Debug/{Id}.Designer.cs", $"[Migration(\"{Id}\")]");
        fs.Seed("/proj/Tracker/Notes.Designer.cs", "no attribute here");
        var runner = Box();
        var console = new StringConsole();

        var exit = await Create(fs, runner, console).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("nothing to rehearse", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task The_migrations_directory_of_the_settings_is_where_the_release_is_read_from()
    {
        var runner = Box();
        var found = Release("""{"host":"deploy@box","name":"tracker","rehearsal":{"migrations":"Tracker/Migrations"}}""");
        var missing = Release("""{"host":"deploy@box","name":"tracker","rehearsal":{"migrations":"Nowhere"}}""");

        var ok = await Create(found, runner, new StringConsole()).ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);
        var none = await Create(missing, runner, new StringConsole()).ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal([0, 1], [ok, none]);
    }

    [Fact]
    public async Task A_query_sql_file_that_is_not_there_is_said()
    {
        var console = new StringConsole();
        var fs = Release("""{"host":"deploy@box","name":"tracker","rehearsal":{"query":{"path":"/api/x","sql":"q.sql","token":"key"}}}""");

        var exit = await Create(fs, Box(), console).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("q.sql is not there", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_box_that_cannot_say_what_is_pending_stops_the_rehearsal()
    {
        var runner = new FakeProcessRunner { CaptureResult = new ProcessResult(255, string.Empty, "ssh: no route\n") };
        var console = new StringConsole();

        var exit = await Create(Release(), runner, console).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("ssh: no route", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => !i.Captured);
    }

    [Fact]
    public async Task What_the_box_names_that_the_release_does_not_have_is_ignored()
    {
        var console = new StringConsole();

        await Create(Release(), Box(pending: $"{Id}\n20200101000000_Stranger"), console).ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal(Id, console.OutText.Trim());
    }

    [Fact]
    public async Task Pending_is_appended_to_what_the_step_output_already_holds()
    {
        var fs = Release();
        fs.Seed("/runner/output", "earlier=1\n");

        await Create(fs, Box(), new StringConsole(), new() { ["GITHUB_OUTPUT"] = "/runner/output" }).ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal($"earlier=1\nmigrations={Id}\n", fs.ReadAllText("/runner/output"));
    }

    [Fact]
    public async Task With_nothing_pending_the_release_must_still_start_on_the_copy()
    {
        var runner = Box(pending: string.Empty);
        var console = new StringConsole();

        var exit = await Create(Release(), runner, console).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("none pending", console.OutText, StringComparison.Ordinal);
        Assert.Matches(" rehearse 'again' 'tracker_rehearsal_[0-9]+_1'$", Assert.Single(runner.Invocations, static i => StepOf(i) == "again").Arguments[^1]);
    }

    [Fact]
    public async Task On_github_actions_every_step_is_a_log_group_and_a_pass_is_said()
    {
        var console = new StringConsole();

        var exit = await Create(Release(), Box(), console, new() { ["GITHUB_ACTIONS"] = "true", ["GITHUB_RUN_ID"] = "3" }).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("::group::Build the release's image on the box (tracker-rehearsal:3-1)", console.OutText, StringComparison.Ordinal);
        Assert.Contains("::endgroup::", console.OutText, StringComparison.Ordinal);
        Assert.Contains("The rehearsal passed", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_image_that_does_not_build_restores_nothing_but_the_cleanup_still_runs()
    {
        var runner = Box(dockerExit: 1);
        var console = new StringConsole();

        var exit = await Create(Release(), runner, console, new() { ["GITHUB_RUN_ID"] = "3" }).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Equal(["cleanup"], runner.Invocations.Select(StepOf).OfType<string>());
        Assert.Contains("did not build", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("restore")]
    [InlineData("snapshot")]
    [InlineData("start")]
    [InlineData("verify")]
    [InlineData("again")]
    [InlineData("query")]
    public async Task The_first_failing_step_ends_the_run_and_the_cleanup_follows_it(string failing)
    {
        var runner = Box(step: step => step == failing ? 7 : 0);
        var console = new StringConsole();

        var exit = await Create(Release("""{"host":"deploy@box","name":"tracker"}""", "// Rehearsal: runs again\n"), runner, console, new() { ["GITHUB_RUN_ID"] = "3" })
            .ExecuteAsync(["rehearse"], CancellationToken.None);

        var expected = Steps.Take(Array.IndexOf(Steps, failing) + 1).Append("cleanup");
        Assert.Equal(1, exit);
        Assert.Equal(expected, runner.Invocations.Select(StepOf).OfType<string>());
        Assert.Contains($"({failing}, exit 7)", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_that_is_cancelled_still_removes_the_copy()
    {
        using var cancel = new CancellationTokenSource();
        var runner = Box(step: step =>
        {
            if (step == "snapshot")
            {
                cancel.Cancel();
            }

            return 0;
        });

        await Create(Release(), runner, new StringConsole()).ExecuteAsync(["rehearse"], cancel.Token);

        Assert.Equal("cleanup", runner.Invocations.Select(StepOf).OfType<string>().Last());
    }

    [Fact]
    public async Task The_apps_settings_checks_and_query_reach_the_box_in_the_script()
    {
        var fs = Release("""
            {"host":"deploy@box","name":"tracker-app","containerPort":8080,"rehearsal":{
              "database":"tracker","server":"sql-tracker","home":"/srv/sql/tracker","memory":"2g","cpus":2,
              "env":{"Zed":"1","Alpha":"two"},"signingKeyEnv":"Jwt__Key","moving":["dbo.Extra"],"awaitOutbox":["%Rematch%"],
              "newest":{"table":"dbo.Transaction","column":"dateTime","timeZone":"Central Europe Standard Time"},
              "query":{"path":"/api/x?from={from}","sql":"q.sql","token":"key","keyPrefix":"tracker_","expect":[200,204]}}}
            """);
        fs.Seed("/proj/q.sql", "SELECT 'x'");
        fs.Seed("/proj/.rask/rehearsal/checks/b-two.sql", "SELECT 2");
        fs.Seed("/proj/.rask/rehearsal/checks/a-one.sql", "-- rehearsal: show\nSELECT 1");
        fs.Seed("/proj/.rask/rehearsal/checks/Bad_Name.sql", "SELECT 3");
        var runner = Box();
        var console = new StringConsole();

        var exit = await Create(fs, runner, console).ExecuteAsync(["rehearse"], CancellationToken.None);

        var script = Assert.Single(runner.Invocations, static i => StepOf(i) == "start").Arguments[^1];
        Assert.Equal(0, exit);
        Assert.Contains("db='\\''tracker'\\''", script, StringComparison.Ordinal);
        Assert.Contains("server='\\''sql-tracker'\\''", script, StringComparison.Ordinal);
        Assert.Contains("port='\\''8080'\\''", script, StringComparison.Ordinal);
        Assert.Contains("memory='\\''2g'\\''", script, StringComparison.Ordinal);
        Assert.Contains("key_env='\\''Jwt__Key'\\''", script, StringComparison.Ordinal);
        Assert.Contains("await_outbox=('\\''%Rematch%'\\'')", script, StringComparison.Ordinal);
        Assert.Contains("newest_zone='\\''Central Europe Standard Time'\\''", script, StringComparison.Ordinal);
        Assert.Contains("query_token='\\''key'\\''", script, StringComparison.Ordinal);
        Assert.Contains("query_expect='\\''200 204'\\''", script, StringComparison.Ordinal);
        Assert.Contains("check_names=('\\''a-one'\\'' '\\''b-two'\\'')", script, StringComparison.Ordinal);
        Assert.Contains("check_rule=('\\''show'\\'' '\\''same'\\'')", script, StringComparison.Ordinal);
        Assert.Contains("Alpha=two\nZed=1", script.Replace("\\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("Bad_Name.sql: a check's name is a-z, 0-9 and -; skipped.", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_script_too_long_for_one_ssh_command_is_refused_before_anything_is_built()
    {
        var fs = Release();
        fs.Seed("/proj/.rask/rehearsal/checks/huge.sql", new string('x', 100_000));
        var runner = Box();
        var console = new StringConsole();

        var exit = await Create(fs, runner, console).ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("too long for one ssh command", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "docker");
    }

    [Theory]
    [InlineData("""{"database":"Bad-Name"}""")]
    [InlineData("""{"server":"a b"}""")]
    [InlineData("""{"home":"relative/dir"}""")]
    [InlineData("""{"memory":"3g; id"}""")]
    [InlineData("""{"cpus":0}""")]
    [InlineData("""{"cpus":65}""")]
    [InlineData("""{"env":{"1bad":"x"}}""")]
    [InlineData("""{"env":{"A":"x\ny"}}""")]
    [InlineData("""{"signingKeyEnv":"a b"}""")]
    [InlineData("""{"awaitOutbox":["%a'b"]}""")]
    [InlineData("""{"moving":["Job"]}""")]
    [InlineData("""{"newest":{"column":"c"}}""")]
    [InlineData("""{"newest":{"table":"dbo.T"}}""")]
    [InlineData("""{"newest":{"table":"dbo.T","column":"c","timeZone":"x'y"}}""")]
    [InlineData("""{"query":{}}""")]
    [InlineData("""{"query":{"path":"/a b"}}""")]
    [InlineData("""{"query":{"path":"/a","token":"basic"}}""")]
    [InlineData("""{"query":{"path":"/a","token":"jwt"}}""")]
    [InlineData("""{"query":{"path":"/a","token":"none","keyPrefix":"a-b"}}""")]
    [InlineData("""{"query":{"path":"/a","expect":[99]}}""")]
    public async Task A_setting_that_is_not_plainly_what_it_says_is_refused(string rehearsal)
    {
        var runner = Box();

        var exit = await Create(Release($$"""{"host":"deploy@box","name":"tracker","rehearsal":{{rehearsal}}}"""), runner, new StringConsole())
            .ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Theory]
    [InlineData("20261201090000_A", "// Rehearsal: rows change in dbo.A dbo.B", new[] { "dbo.A", "dbo.B" })]
    [InlineData("20261201090000_A", "  //Rehearsal:  rows change in dbo.A nope dbo.A\r\n// Rehearsal: rows change in dbo.C", new[] { "dbo.A", "dbo.C" })]
    [InlineData("20261201090000_A", "// unrelated", new string[0])]
    public async Task The_tables_a_migration_declares_reach_the_again_step(string id, string source, string[] tables)
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"tracker"}""");
        fs.Seed($"/proj/M/{id}.Designer.cs", $"[Migration(\"{id}\")]");
        fs.Seed($"/proj/M/{id}.cs", source + "\n// Rehearsal: runs again");
        var runner = Box(pending: id);

        await Create(fs, runner, new StringConsole()).ExecuteAsync(["rehearse"], CancellationToken.None);

        var script = Assert.Single(runner.Invocations, static i => StepOf(i) == "again").Arguments[^1];
        var expected = tables.Length == 0 ? "declared=()" : "declared=(" + string.Join(' ', tables.Select(static t => "'\\''" + t + "'\\''")) + ")";
        Assert.Contains(expected, script, StringComparison.Ordinal);
    }
}
