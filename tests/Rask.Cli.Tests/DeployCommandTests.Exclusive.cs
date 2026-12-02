using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
/// A new image whose pending migrations rewrite the rows — Rask's time-ordered Guid rewrite on SQL Server — is never
/// started beside the old version: the deploy asks it <c>rask db pending</c> first, holds (stops and keeps) the old one,
/// runs the migrations as a step of their own, and only then starts the app and gates it. An image that cannot answer
/// stops the deploy before anything moves — never a side-by-side start on a guess — unless its Rask predates the question.
/// </summary>
public sealed partial class DeployCommandTests
{
    private const string ExclusivePending = "20261127000000_AddDrivers\n20261127000001_OrderGuidsByTime exclusive\n";

    private const string Curl = "curlimages/curl:8.23.0";

    [Fact]
    public async Task An_exclusive_migration_holds_the_old_colour_migrates_as_its_own_step_then_starts_the_new_one()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => ExclusivePending, migrateExit: 0) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var all = runner.Invocations.ToList();
        var asked = all.FindIndex(static i => i.Arguments.Contains("--rm") && i.Arguments.Contains("pending"));
        var stopped = all.FindIndex(static i => i.Arguments.Contains("stop") && i.Arguments.Contains("demo-blue"));
        var heldAside = all.FindIndex(static i => i.Arguments is [.., "rename", "demo-blue", "demo-held"]);
        var migrated = all.FindIndex(static i => i.Arguments is [.., "demo:current", "rask", "db", "migrate"] && i.Arguments.Contains("-d"));
        var started = all.FindIndex(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green"));
        var dropped = all.FindLastIndex(static i => i.Arguments is [.., "rm", "-f", "demo-held"]);
        Assert.True(asked >= 0 && asked < stopped && stopped < heldAside && heldAside < migrated && migrated < started && started < dropped,
            "asked, then the old colour stopped and kept, then migrated, then the new one started, and only then the kept one removed");
        Assert.DoesNotContain(all.Take(started), static i => i.Arguments is [.., "rm", "-f", "demo-blue"]);
        Assert.Contains("Stopping demo-blue: 20261127000001_OrderGuidsByTime must run alone", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("stop-then-start", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_health_wait_starts_only_once_the_migration_step_has_exited()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => ExclusivePending, migrateExit: 0) };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var all = runner.Invocations.ToList();
        var followed = all.FindIndex(static i => i.Arguments.Contains("logs") && i.Arguments.Contains("--follow") && i.Arguments.Contains("demo-migrate"));
        var exited = all.FindIndex(static i => i.Arguments.Contains("{{.State.ExitCode}}") && i.Arguments.Contains("demo-migrate"));
        var probed = all.FindIndex(static i => i.Arguments.Contains(Curl));
        Assert.True(followed >= 0 && followed < exited && exited < probed, "the health check never runs while the migration does");
    }

    /// <summary>
    /// TA, 2026-12-01: the exclusive rewrite of a production table took ~268 s. The app ran it inside its own start, the
    /// deploy's health wait (one minute, from the container's start) ran out first, and the container was removed in the
    /// middle of its migration. Now the migration is its own step, as long as it takes, and the minute is the app's start alone.
    /// </summary>
    [Fact]
    public async Task An_exclusive_migration_longer_than_the_health_window_completes_and_the_app_is_gated_after_it()
    {
        var fs = new FakeFileSystem();
        var clock = new SteppedClock();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Migrating(Captures("ta-blue\tta\tppta.hu\tblue\n"), _ => "20261130132842_RaskMomentsInUtc exclusive\n", migrateExit: 0, container: "ta-migrate"),
            // Following the step's output lasts as long as the migration: 268 seconds on the deploy's clock.
            DuringRunAsync = _ => clock.Pause(TimeSpan.FromSeconds(268), CancellationToken.None),
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);
        command.Clock = clock;
        command.ReadinessTimeout = TimeSpan.FromSeconds(60);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "ppta.hu", "--app", "ta"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.True(clock.Elapsed > command.ReadinessTimeout, "the migration outlasted the health window");
        var all = runner.Invocations.ToList();
        var exited = all.FindIndex(static i => i.Arguments.Contains("{{.State.ExitCode}}") && i.Arguments.Contains("ta-migrate"));
        var started = all.FindIndex(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("ta-green"));
        var probed = all.FindIndex(static i => i.Arguments.Contains(Curl));
        Assert.True(exited >= 0 && exited < started && started < probed, "migrated, then started, then health-checked");
        Assert.DoesNotContain(all.Skip(started), static i => i.Arguments is [.., "rm", "-f", "ta-green"]);
        Assert.DoesNotContain(all, static i => i.Arguments is [.., "stop", _, _, "ta-migrate"]);
        Assert.Contains("Migrated ta: 20261130132842_RaskMomentsInUtc.", console.OutText, StringComparison.Ordinal);
        Assert.Contains("Deployed.", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_migration_that_fails_before_it_commits_starts_the_old_version_again_and_saves_the_step_s_log()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => ExclusivePending, migrateExit: 1) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        var all = runner.Invocations.ToList();
        var saved = all.FindIndex(static i => i.Arguments is [.., "logs", "--tail", "all", "--timestamps", "demo-migrate"]);
        var copied = all.FindIndex(static i => i.Arguments.Contains("cp") && i.Arguments.Contains("demo-migrate:/data"));
        var renamedBack = all.FindIndex(static i => i.Arguments is [.., "rename", "demo-held", "demo-blue"]);
        var restarted = all.FindIndex(static i => i.Arguments is [.., "start", "demo-blue"]);
        Assert.True(saved >= 0 && saved < copied && copied < renamedBack && renamedBack < restarted, "the log saved, then the old version back under its own name");
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green"));
        Assert.DoesNotContain(all.Skip(saved), static i => i.Arguments is [.., "rm", "-f", "demo-blue" or "demo-held" or "demo-migrate"]);
        Assert.Contains("Migration failed: no such column", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("did not commit", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("demo-blue serves again", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_migration_step_past_its_deadline_is_stopped_and_the_old_version_started_again()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => ExclusivePending, migrateExit: null) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);
        command.Deadlines = DeployDeadlines.Default with { Migrate = TimeSpan.Zero };

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains(runner.Invocations, static i => i.Arguments is [.., "stop", "-t", "60", "demo-migrate"]);
        Assert.Contains(runner.Invocations, static i => i.Arguments is [.., "start", "demo-blue"]);
        Assert.Contains("migrateTimeout", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_version_that_fails_after_its_migration_committed_deletes_nothing_and_says_how_to_recover()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => ExclusivePending, migrateExit: 0),
            RunHandler = static args => args.Contains(Curl) ? 1 : 0, // the new version never answers
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        var all = runner.Invocations.ToList();
        var started = all.FindIndex(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green"));
        Assert.DoesNotContain(all.Skip(started), static i => i.Arguments is [.., "rm", "-f", "demo-held" or "demo-blue"]);
        Assert.DoesNotContain(all.Skip(started), static i => i.Arguments is [.., "rm", "-f", "demo-green"]);
        Assert.DoesNotContain(all, static i => i.Arguments is [.., "start", "demo-blue"]);
        Assert.Contains(all, static i => i.Arguments is [.., "logs", "--tail", "all", "--timestamps", "demo-green"]);
        Assert.Contains(all, static i => i.Arguments is [.., "rename", "demo-green", "demo-failed"]);
        Assert.Contains("demo is DOWN", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("Nothing was deleted", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("docker -H ssh://deploy@box logs demo-failed", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("rename demo-held demo-blue", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("restored from a backup", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_migration_whose_commit_cannot_be_told_keeps_the_old_version_stopped()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), asked => asked == 1 ? ExclusivePending : null, migrateExit: 1),
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments is [.., "start", "demo-blue"]);
        Assert.Contains("Could not ask the new image again", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("__EFMigrationsHistory", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_migration_that_committed_its_exclusive_step_keeps_the_old_version_stopped()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), asked => asked == 1 ? ExclusivePending : "20261127000002_Later\n", migrateExit: 1),
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments is [.., "start", "demo-blue"]);
        Assert.Contains("20261127000001_OrderGuidsByTime committed before the step failed", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "", "rask db pending could not read the database: Login failed for user 'ta'.", "it exited 1")]
    [InlineData(134, "", "Unhandled exception. System.InvalidOperationException: Applying 20261130082536_RaskMomentsInUtc failed", "it exited 134")]
    public async Task A_new_image_that_cannot_say_what_it_would_migrate_stops_the_deploy_before_anything_moves(
        int exitCode, string output, string error, string said)
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Answering(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), new ProcessResult(exitCode, output, error)) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("stop") && i.Arguments.Contains("demo-blue"));
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green"));
        Assert.Contains("Could not ask the new image of demo which migrations are pending", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains(said, console.ErrorText, StringComparison.Ordinal);
        Assert.Contains(error, console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("Not deploying — nothing was stopped or started", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_image_whose_rask_predates_the_pending_question_deploys_as_before()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Answering(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), new ProcessResult(2, "", "Unknown command 'rask db pending'.\nUsage: dotnet <App>.dll rask <command>")) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var all = runner.Invocations.ToList();
        var started = all.FindIndex(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green"));
        var stopped = all.FindIndex(static i => i.Arguments.Contains("stop") && i.Arguments.Contains("demo-blue"));
        Assert.True(started >= 0 && started < stopped, "side by side, as before the probe");
        Assert.Contains("predates `rask db pending`", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_image_that_starts_its_server_instead_of_answering_deploys_as_before()
    {
        var fs = new FakeFileSystem();
        var captures = Captures("demo-blue\tdemo\tdemo.example.com\tblue\n");
        var runner = new FakeProcessRunner
        {
            CaptureHandler = args =>
                args.Count > 3 && args[^1] == "pending" ? throw new TimeoutException("`docker run` did not finish within 2m")
                : args.Contains("logs") && args.Contains("demo-pending-migrations") ? new ProcessResult(0, "info: Microsoft.Hosting.Lifetime[14]\n      Now listening on: http://[::]:8080\n", "")
                : captures(args),
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, static i => i.Arguments is [.., "rm", "-f", "demo-pending-migrations"]);
        Assert.Contains("it started its server instead of answering", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_port_deploy_whose_new_image_cannot_answer_leaves_the_old_container_running()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Answering(Captures(), new ProcessResult(1, "", "rask db pending could not read the database")) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("stop") && i.Arguments.Contains("shop"));
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("-d") && i.Arguments.Contains("shop:current"));
        Assert.Contains("the running shop keeps serving", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_command_one_off_is_cut_short_long_before_an_ordinary_step()
    {
        var pending = DockerCommands.BuildPendingMigrationsArguments("deploy@box", "demo", "demo.example.com", []);
        var busy = DockerCommands.BuildJobsBusyArguments("deploy@box", "demo", "demo.example.com", [], "sha256:abc");

        Assert.Equal(DeployDeadlines.AppCommand, DeployDeadlines.Default.For(pending));
        Assert.Equal(DeployDeadlines.AppCommand, DeployDeadlines.Default.For(busy));
        Assert.True(DeployDeadlines.AppCommand < DeployDeadlines.Default.Step);
    }

    [Fact]
    public async Task Without_an_exclusive_migration_the_old_colour_keeps_serving_while_the_migration_step_runs()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => "20261127000000_AddDrivers\n", migrateExit: 0) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var all = runner.Invocations.ToList();
        var migrated = all.FindIndex(static i => i.Arguments is [.., "rask", "db", "migrate"]);
        var stopped = all.FindIndex(static i => i.Arguments.Contains("stop") && i.Arguments.Contains("demo-blue"));
        var started = all.FindIndex(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green"));
        Assert.True(migrated >= 0 && migrated < started && started < stopped, "migrated, then the new colour started while the old one still served");
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("rename"));
        Assert.DoesNotContain("stop-then-start", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_first_deploy_has_no_old_colour_to_ask_about()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Pending(Captures(), ExclusivePending) };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("--rm") && i.Arguments.Contains("pending"));
    }

    [Fact]
    public async Task A_rollback_never_asks_the_image_it_goes_back_to()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"demo","domain":"demo.example.com"}""");
        var runner = new FakeProcessRunner { CaptureHandler = Answering(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), new ProcessResult(2, "", "Unknown command")) };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["rollback"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("pending"));
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("migrate"));
    }

    [Fact]
    public async Task The_container_a_rewriting_deploy_starts_carries_the_migration_it_ran()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Migrating(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), _ => ExclusivePending, migrateExit: 0) };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var started = runner.Invocations.Single(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green")).Arguments.ToList();
        var label = started.IndexOf("rask.rewrote=20261127000001_OrderGuidsByTime");
        Assert.True(label > 0 && started[label - 1] == "--label", string.Join(" ", started));
    }

    [Fact]
    public async Task A_rollback_past_a_deploy_that_rewrote_the_rows_is_refused_before_anything_moves()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"demo","domain":"demo.example.com"}""");
        var runner = new FakeProcessRunner { CaptureHandler = Captures(RewrittenListing) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["rollback"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("Not rolling back demo: the version serving now was deployed with 20261127000001_OrderGuidsByTime", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("rask db restore <file> --remote", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("demo:previous") || i.Arguments.Contains("tag") || i.Arguments.Contains("stop"));
    }

    [Fact]
    public async Task Accepting_the_rewritten_data_rolls_back_and_says_over_what()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"demo","domain":"demo.example.com"}""");
        var runner = new FakeProcessRunner { CaptureHandler = Captures(RewrittenListing) };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["rollback", "--accept-rewritten-data"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("Rolling demo back over the rows 20261127000001_OrderGuidsByTime rewrote", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains(runner.Invocations, static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo:previous"));
    }

    [Fact]
    public async Task Accepting_rewritten_data_means_nothing_to_a_deploy_and_is_refused_there()
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "demo", "--accept-rewritten-data"], CancellationToken.None);

        Assert.NotEqual(0, exit);
        Assert.Contains("--accept-rewritten-data only applies to `rask deploy rollback`", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations);
    }

    // The serving colour of a deploy that ran an exclusive migration, as `docker ps` lists it (rask.rewrote last).
    private const string RewrittenListing = "demo-blue\tdemo\tdemo.example.com\tblue\t8080\t\t20261127000001_OrderGuidsByTime\n";

    [Fact]
    public async Task A_redeploy_after_a_failed_start_that_rewrote_the_rows_carries_what_it_rewrote()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = ParkedAfterARewrite(Captures(), "shop-failed") };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(0, exit);
        var started = runner.Invocations.Single(static i => i.Arguments.Contains("shop:current") && i.Arguments.Contains("-p")).Arguments.ToList();
        var label = started.IndexOf("rask.rewrote=20261127000001_OrderGuidsByTime");
        Assert.True(label > 0 && started[label - 1] == "--label", string.Join(" ", started));
        Assert.Contains("shop-failed ran 20261127000001_OrderGuidsByTime before it failed", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_deploy_after_a_version_that_served_since_the_failure_carries_no_rewrite_of_it()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = ParkedAfterARewrite(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), "demo-failed") };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var started = runner.Invocations.Single(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green")).Arguments;
        Assert.DoesNotContain(started, static a => a.StartsWith("rask.rewrote=", StringComparison.Ordinal));
    }

    // The deploy flow's captures, with a version parked by a failed start after its exclusive migration committed.
    private static Func<IReadOnlyList<string>, ProcessResult> ParkedAfterARewrite(Func<IReadOnlyList<string>, ProcessResult> captures, string failed) => args =>
        args.Contains("inspect") && args[^1] == failed && args.Any(static a => a.Contains(DockerCommands.RewroteLabel, StringComparison.Ordinal))
            ? new ProcessResult(0, "label=20261127000001_OrderGuidsByTime\n", string.Empty)
            : captures(args);

    [Fact]
    public async Task A_failed_port_start_after_an_exclusive_migration_is_not_rolled_back_onto_the_old_code()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Migrating(Captures(), _ => ExclusivePending, migrateExit: 0, container: "shop-migrate"),
            RunHandler = static args => args.Contains(Curl) ? 1 : 0, // the probe fails
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments is [.., "start", "shop"]);
        var all = runner.Invocations.ToList();
        Assert.DoesNotContain(all.Skip(all.FindIndex(static i => i.Arguments.Contains("shop:current") && i.Arguments.Contains("-p"))), static i => i.Arguments is [.., "rm", "-f", "shop-held"]);
        Assert.Contains("shop is DOWN", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("shop-held", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_version_that_fails_its_readiness_probe_is_taken_out_and_the_old_colour_serves_on()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"),
            RunHandler = static args => args.Contains(Curl) && args[^1].EndsWith("/health/ready", StringComparison.Ordinal) ? 1 : 0,
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo", "--ready-path", "/health/ready"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("failed its readiness probe at /health/ready", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains(runner.Invocations, static i => i.Arguments is [.., "rename", "demo-green", "demo-failed"]);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("stop") && i.Arguments.Contains("demo-blue"));
    }

    [Fact]
    public void The_pending_answer_names_every_migration_and_marks_the_exclusive_ones()
    {
        var pending = PendingMigrations.Parse(ExclusivePending + "\n  \n");

        Assert.Equal(["20261127000000_AddDrivers", "20261127000001_OrderGuidsByTime"], pending.All);
        Assert.Equal(["20261127000001_OrderGuidsByTime"], pending.Exclusive);
        Assert.True(pending.StillPending(["20261127000001_OrderGuidsByTime"]));
        Assert.False(PendingMigrations.Parse("").Any);
    }

    [Fact]
    public void The_new_image_is_asked_on_the_app_s_network_and_volume_and_runs_nothing_else()
    {
        var args = DockerCommands.BuildPendingMigrationsArguments("deploy@box", "demo", "demo.example.com", ["Rask__ConnectionStrings__App=Server=db"]);

        Assert.Equal(["-H", "ssh://deploy@box", "run", "--rm", "--name", "demo-pending-migrations", "--network", DeployCommand.Network], args.Take(8));
        Assert.Equal(["demo:current", "rask", "db", "pending"], args.TakeLast(4));
        Assert.Contains("demo-data:/data", args);
        Assert.Contains("Rask__ConnectionStrings__App=Server=db", args);
        Assert.DoesNotContain("Rask__ConnectionStrings__App=Data Source=/data/app.db", args);
        Assert.DoesNotContain("-p", args);
        Assert.DoesNotContain("--restart", args);
    }

    [Fact]
    public void The_migration_step_runs_detached_and_kept_on_the_app_s_network()
    {
        var args = DockerCommands.BuildMigrateArguments("deploy@box", "demo", "demo.example.com", []);

        Assert.Equal(["-H", "ssh://deploy@box", "run", "-d", "--name", "demo-migrate", "--network", DeployCommand.Network], args.Take(8));
        Assert.Equal(["demo:current", "rask", "db", "migrate"], args.TakeLast(4));
        Assert.DoesNotContain("--rm", args);
        Assert.DoesNotContain("--restart", args);
    }

    // The deploy flow's captures, with the new image answering `rask db pending` with `pending`.
    private static Func<IReadOnlyList<string>, ProcessResult> Pending(Func<IReadOnlyList<string>, ProcessResult> captures, string pending) =>
        Answering(captures, new ProcessResult(0, pending, string.Empty));

    // The deploy flow's captures, with the new image's `rask db pending` ending as `answer` says.
    private static Func<IReadOnlyList<string>, ProcessResult> Answering(Func<IReadOnlyList<string>, ProcessResult> captures, ProcessResult answer) => args =>
        args.Count > 3 && args[^1] == "pending" ? answer : captures(args);

    /// <summary>
    /// The deploy flow's captures with a migration step: the n-th `rask db pending` answers <paramref name="pending"/>(n) (null:
    /// it fails), and the step's container has exited with <paramref name="migrateExit"/> — or, null, still runs.
    /// </summary>
    private static Func<IReadOnlyList<string>, ProcessResult> Migrating(
        Func<IReadOnlyList<string>, ProcessResult> captures, Func<int, string?> pending, int? migrateExit, string container = "demo-migrate")
    {
        var asked = 0;
        return args =>
        {
            if (args.Count > 3 && args[^1] == "pending")
            {
                return pending(Interlocked.Increment(ref asked)) is { } answer
                    ? new ProcessResult(0, answer, string.Empty)
                    : new ProcessResult(1, string.Empty, "rask db pending could not read the database");
            }

            if (args.Contains(container) && args.Contains("{{.State.Running}}"))
            {
                return new ProcessResult(0, migrateExit is null ? "true\n" : "false\n", string.Empty);
            }

            if (args.Contains(container) && args.Contains("{{.State.ExitCode}}"))
            {
                return new ProcessResult(0, $"{migrateExit ?? 0}\n", string.Empty);
            }

            return args.Contains(container) && args.Contains("logs")
                ? new ProcessResult(0, "2026-12-01T04:47:08.1Z info: Applying\n", "2026-12-01T04:47:09.1Z Migration failed: no such column\n")
                : captures(args);
        };
    }
}
