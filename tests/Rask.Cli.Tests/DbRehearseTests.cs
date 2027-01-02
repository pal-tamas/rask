using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Tests;

/// <summary>
/// <c>rask db rehearse</c> rehearses a release's migrations on a fresh copy of production on its box: it asks the box what
/// production lacks, builds the image there, and runs <c>rehearse.sh</c>'s steps over ssh in order — the clean-up always —
/// configured from <c>.rask/deploy.json</c> and the release's own sources.
/// </summary>
public sealed class DbRehearseTests
{
    private const string First = "20261201090000_Initial";
    private const string Second = "20261207140000_LentChipsPinned";

    private static readonly string[] Steps = ["restore", "snapshot", "start", "verify", "again", "query", "cleanup"];

    private static FakeFileSystem Release(string deployJson = """{"host":"deploy@box","name":"tracker"}""")
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", deployJson);
        fs.Seed($"/proj/Tracker/Migrations/{First}.Designer.cs", $"[Migration(\"{First}\")]\npartial class Initial;");
        fs.Seed($"/proj/Tracker/Migrations/{First}.cs", "partial class Initial;");
        fs.Seed($"/proj/Tracker/Migrations/{Second}.Designer.cs", $"[Migration(\"{Second}\")]\npartial class LentChipsPinned;");
        fs.Seed($"/proj/Tracker/Migrations/{Second}.cs", "// Rehearsal: rows change in dbo.Chip\n// Rehearsal: runs again\npartial class LentChipsPinned;");
        fs.Seed("/proj/.rask/rehearsal/checks/chips.sql", "-- rehearsal: same or 0 | 0\nSELECT 1");
        return fs;
    }

    private static DbCommand Create(FakeFileSystem fs, FakeProcessRunner runner, StringConsole console, Dictionary<string, string>? environment = null) =>
        new(console, fs, runner, "/proj") { ReadEnvironment = name => environment?.GetValueOrDefault(name) };

    private static string? StepOf(ProcessInvocation invocation) =>
        invocation.FileName == "ssh" ? Steps.FirstOrDefault(step => invocation.Arguments[^1].Contains($" rehearse '{step}'", StringComparison.Ordinal)) : null;

    private static FakeProcessRunner Box(string pending = Second, Func<string?, int>? step = null) => new()
    {
        CaptureHandler = args => args[^1].Contains(" rehearse 'pending'", StringComparison.Ordinal)
            ? new ProcessResult(0, pending + "\n", string.Empty)
            : new ProcessResult(0, string.Empty, string.Empty),
        RunHandler = args => step?.Invoke(Steps.FirstOrDefault(s => args[^1].Contains($" rehearse '{s}'", StringComparison.Ordinal))) ?? 0,
    };

    [Fact]
    public async Task Pending_prints_what_production_lacks_and_hands_it_to_the_workflow()
    {
        var fs = Release();
        var console = new StringConsole();
        var command = Create(fs, Box(), console, new() { ["GITHUB_OUTPUT"] = "/runner/output" });

        var exit = await command.ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(Second, console.OutText.Trim());
        Assert.Equal($"migrations={Second}\n", fs.ReadAllText("/runner/output"));
    }

    [Fact]
    public async Task The_box_is_asked_about_every_migration_of_the_release_in_order()
    {
        var runner = Box();
        var command = Create(Release(), runner, new StringConsole());

        await command.ExecuteAsync(["rehearse", "--pending"], CancellationToken.None);

        var asked = Assert.Single(runner.Invocations, static i => i.Captured);
        Assert.EndsWith($" rehearse 'pending' '{First}' '{Second}'", asked.Arguments[^1], StringComparison.Ordinal);
        Assert.StartsWith("sudo bash -c '#!/usr/bin/env bash\ndb='\\''tracker'\\''", asked.Arguments[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rehearsal_builds_on_the_box_and_runs_every_step_in_order_on_the_runs_copy()
    {
        var runner = Box();
        var command = Create(Release(), runner, new StringConsole(), new() { ["GITHUB_RUN_ID"] = "46581178757", ["GITHUB_RUN_ATTEMPT"] = "2" });

        var exit = await command.ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(0, exit);
        var build = Assert.Single(runner.Invocations, static i => i.FileName == "docker");
        Assert.Equal(MigrationRehearsal.BuildArguments("deploy@box", "tracker-rehearsal:46581178757-2"), build.Arguments);
        Assert.Equal(["restore", "snapshot", "start", "verify", "again", "query", "cleanup"], runner.Invocations.Select(StepOf).OfType<string>());
        Assert.All(runner.Invocations.Where(i => StepOf(i) is not null), static i => Assert.Contains(" 'tracker_rehearsal_46581178757_2'", i.Arguments[^1], StringComparison.Ordinal));
    }

    [Fact]
    public async Task Only_a_pending_data_step_marked_to_run_again_runs_again_and_its_declared_tables_reach_the_box()
    {
        var runner = Box();
        var command = Create(Release(), runner, new StringConsole(), new() { ["GITHUB_RUN_ID"] = "7" });

        await command.ExecuteAsync(["rehearse"], CancellationToken.None);

        var again = Assert.Single(runner.Invocations, static i => StepOf(i) == "again").Arguments[^1];
        Assert.EndsWith($" rehearse 'again' 'tracker_rehearsal_7_1' '{Second}'", again, StringComparison.Ordinal);
        Assert.Contains("declared=('\\''dbo.Chip'\\'')", again, StringComparison.Ordinal);
        Assert.Contains("check_rule=('\\''same or 0|0'\\'')", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_step_stops_the_rehearsal_and_the_copy_is_still_removed()
    {
        var runner = Box(step: static step => step == "start" ? 1 : 0);
        var console = new StringConsole();
        var command = Create(Release(), runner, console, new() { ["GITHUB_RUN_ID"] = "7" });

        var exit = await command.ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Equal(["restore", "snapshot", "start", "cleanup"], runner.Invocations.Select(StepOf).OfType<string>());
        Assert.Contains("The release migrates the copy as it starts", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_setting_that_is_not_plainly_what_it_says_is_refused_before_anything_runs()
    {
        var runner = Box();
        var command = Create(Release("""{"host":"deploy@box","name":"tracker","rehearsal":{"database":"tracker]; DROP DATABASE tracker; --"}}"""), runner, new StringConsole());

        var exit = await command.ExecuteAsync(["rehearse"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Rehearse_options_are_refused_on_other_actions()
    {
        var runner = Box();
        var command = Create(Release(), runner, new StringConsole());

        var exit = await command.ExecuteAsync(["list", "--pending"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public void The_settings_reach_the_box_with_rasks_own_host_tables_and_the_newest_row_bracketed()
    {
        var config = new DeployConfig { Rehearsal = new RehearsalSettings { Newest = new RehearsalNewest { Table = "dbo.Transaction", Column = "dateTime" }, Moving = ["dbo.Session"] } };
        Assert.True(RehearsalBox.TryResolve(config, "tracker", out var box, out _));

        var settings = MigrationRehearsal.Settings(box, new RehearsalRelease([], [], string.Empty), []).ToDictionary(static s => s.Key, static s => s.Value);

        Assert.Equal("[dbo].[Transaction]", settings["newest_table"]);
        Assert.Equal("mssql-tracker", settings["server"]);
        Assert.Equal("/srv/mssql/tracker", settings["home"]);
        Assert.StartsWith("dbo\\.Job|dbo\\.OutboxMessage|", (string)settings["moving"], StringComparison.Ordinal);
        Assert.EndsWith("|dbo\\.Session", (string)settings["moving"], StringComparison.Ordinal);
        Assert.Equal("200", settings["query_expect"]);
    }

    [Theory]
    [InlineData("SELECT 1", "same")]
    [InlineData("-- rehearsal: show\nSELECT 1", "show")]
    [InlineData("-- Rehearsal: same or 0 | 0\r\nSELECT 1", "same or 0|0")]
    public void A_checks_rule_is_its_rehearsal_line(string sql, string rule)
    {
        var text = sql;

        var read = RehearsalSource.Rule(text);

        Assert.Equal(rule, read);
    }

    [Fact]
    public void The_box_script_ships_inside_the_cli_and_holds_every_step()
    {
        var name = "rehearse.sh";

        var script = BoxScript.Load(name);

        string[] cases = ["pending)", "restore)", "snapshot)", "start)", "verify)", "again)", "query)", "cleanup)"];
        Assert.All(cases, step => Assert.Contains(step, script, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("dbo.Chip|5\ndbo.RefreshToken|70\n", "dbo.Chip|5\n", "dbo.RefreshToken", "   dbo.RefreshToken 70 -> missing (declared by a migration)", 0)]
    [InlineData("dbo.Chip|5\ndbo.RefreshToken|70\n", "dbo.Chip|5\n", "dbo.Other", "!! dbo.RefreshToken 70 -> missing", 1)]
    [InlineData("dbo.Chip|5\ndbo.RefreshToken|0\n", "dbo.Chip|5\n", "dbo.Other", "   dbo.RefreshToken empty -> dropped", 0)]
    [InlineData("dbo.Chip|5\n", "dbo.Chip|5\ndbo.Fresh|0\n", "dbo.Other", "   dbo.Fresh new, empty", 0)]
    [InlineData("dbo.Chip|5\n", "dbo.Chip|5\ndbo.Fresh|3\n", "dbo.Other", "!! dbo.Fresh missing -> 3", 1)]
    public void The_row_counts_let_a_declared_table_go_and_a_new_table_come_empty(string before, string after, string declared, string line, int exit)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the box script is bash");
        var dir = Directory.CreateTempSubdirectory("rask-rehearse-counts-").FullName;
        File.WriteAllText(Path.Combine(dir, "before.counts"), before);
        File.WriteAllText(Path.Combine(dir, "after.counts"), after);
        var script = BoxScript.Load("rehearse.sh");
        var start = script.IndexOf("compare_counts() {", StringComparison.Ordinal);
        var function = script[start..(script.IndexOf("\n}\n", start, StringComparison.Ordinal) + 3)];

        var (code, output) = RunBash($"set -euo pipefail; moving='dbo\\.Job'; declared=('{declared}')\n{function}compare_counts '{dir}' before after", dir);

        Assert.Contains(line, output, StringComparison.Ordinal);
        Assert.Equal(exit, code);
    }

    [Fact]
    public void Each_servers_snapshots_keep_apart_from_another_servers_copy_of_the_same_name()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the box script is bash");
        var dir = Directory.CreateTempSubdirectory("rask-rehearse-state-").FullName;
        var script = BoxScript.Load("rehearse.sh");
        var start = script.IndexOf("state() {", StringComparison.Ordinal);
        var function = script[start..(script.IndexOf('\n', start) + 1)];

        var (code, output) = RunBash($"set -euo pipefail; prefix=tracker\n{function}server=mssql-tracker; state tracker_rehearsal_7_1; server=mssql-staging; state tracker_rehearsal_7_1", dir);

        Assert.Equal(0, code);
        Assert.Equal(["/var/tmp/tracker-rehearsal/mssql-tracker-tracker_rehearsal_7_1", "/var/tmp/tracker-rehearsal/mssql-staging-tracker_rehearsal_7_1"], output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    private static (int Exit, string Output) RunBash(string script, string dir)
    {
        var start = new System.Diagnostics.ProcessStartInfo("bash") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(script);
        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        Directory.Delete(dir, recursive: true);
        return (process.ExitCode, output);
    }
}
