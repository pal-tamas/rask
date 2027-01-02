using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Tests;

/// <summary>
/// A deploy never cuts uninterruptible work (<c>Jobs.Enqueue(job).Uninterruptible()</c>): it asks the running version
/// <c>rask jobs busy</c> before it stops or switches it, waits while any runs, and past <c>--wait-for-work</c> changes
/// nothing and fails — unless <c>--force</c>.
/// </summary>
public sealed partial class DeployCommandTests
{
    private const string PrinterWork = "AtPrinter 0193 in lane printer-7, started 2026-11-28T09:14:03Z\n";

    [Fact]
    public async Task A_port_deploy_waits_out_uninterruptible_work_before_it_stops_the_old_container()
    {
        var fs = new FakeFileSystem();
        var answers = new Queue<ProcessResult>([Busy(), Busy(), new ProcessResult(0, "", "")]);
        var runner = new FakeProcessRunner { CaptureHandler = Working(Captures(), answers) };
        var console = new StringConsole();
        var clock = new SteppedClock();
        var command = Waiting(Create(fs, runner, console), clock);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(0, exit);
        var all = runner.Invocations.ToList();
        var lastAsk = all.FindLastIndex(IsBusyAsk);
        var stopped = all.FindIndex(static i => i.Arguments.Contains("stop") && i.Arguments.Contains("shop"));
        Assert.True(lastAsk >= 0 && lastAsk < stopped, "asked until free, then the old container stopped");
        Assert.Equal(3, all.Count(IsBusyAsk));
        Assert.Equal([TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15)], clock.Pauses);
        Assert.Contains("AtPrinter 0193 in lane printer-7", console.OutText, StringComparison.Ordinal);
        Assert.Contains("uninterruptible work has ended", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Work_still_running_when_the_wait_runs_out_stops_the_deploy_with_nothing_changed()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Working(Captures(), always: Busy()) };
        var console = new StringConsole();
        var clock = new SteppedClock();
        var command = Waiting(Create(fs, runner, console), clock);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000", "--wait-for-work", "1"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("stop") && i.Arguments.Contains("shop"));
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("-d") && i.Arguments.Contains("shop:current"));
        Assert.Equal(TimeSpan.FromMinutes(1), clock.Elapsed);
        Assert.Contains("still runs after 1m: not deploying", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("--force", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Force_deploys_over_running_work_at_once_and_names_what_it_cuts()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Working(Captures(), always: Busy()) };
        var console = new StringConsole();
        var clock = new SteppedClock();
        var command = Waiting(Create(fs, runner, console), clock);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000", "--force"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Single(runner.Invocations, IsBusyAsk);
        Assert.Empty(clock.Pauses);
        Assert.Contains("--force: deploying over shop's uninterruptible work", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("AtPrinter 0193", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_domain_deploy_waits_out_the_running_colour_s_work_before_the_new_colour_starts()
    {
        var fs = new FakeFileSystem();
        var answers = new Queue<ProcessResult>([Busy(), new ProcessResult(0, "", "")]);
        var runner = new FakeProcessRunner { CaptureHandler = Working(Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), answers) };
        var command = Waiting(Create(fs, runner, new StringConsole()), new SteppedClock());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var all = runner.Invocations.ToList();
        var inspected = all.FindIndex(static i => i.Arguments.Contains("{{.Image}}") && i.Arguments.Contains("demo-blue"));
        var lastAsk = all.FindLastIndex(IsBusyAsk);
        var started = all.FindIndex(static i => i.Arguments.Contains("-d") && i.Arguments.Contains("demo-green"));
        Assert.True(inspected >= 0 && inspected < lastAsk && lastAsk < started, "the running colour asked, then the new one started");
        Assert.Contains("--network", all[lastAsk].Arguments);
        Assert.Contains("sha256:old", all[lastAsk].Arguments);
    }

    [Fact]
    public async Task A_version_that_could_not_read_its_jobs_is_never_taken_for_idle()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Working(Captures(), always: new ProcessResult(1, "", "rask jobs busy could not read the jobs: timeout")) };
        var console = new StringConsole();
        var command = Waiting(Create(fs, runner, console), new SteppedClock());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000", "--wait-for-work", "0"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("shop could not say whether uninterruptible work runs", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("could not read the jobs: timeout", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_running_version_from_before_rask_jobs_busy_is_deployed_over_as_before()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Working(Captures(), always: new ProcessResult(2, "", "Unknown command 'rask jobs busy'.")) };
        var console = new StringConsole();
        var command = Waiting(Create(fs, runner, console), new SteppedClock());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Single(runner.Invocations, IsBusyAsk);
        Assert.Contains("cannot say whether uninterruptible work runs", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_is_asked_when_no_version_runs()
    {
        var fs = new FakeFileSystem();
        var captures = Captures();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = args => args.Contains("{{.Image}}") ? new ProcessResult(1, "", "No such object: shop") : captures(args),
        };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain(runner.Invocations, IsBusyAsk);
    }

    [Fact]
    public async Task The_wait_for_work_is_read_from_deploy_json_and_a_turned_one_is_remembered()
    {
        var fs = new FakeFileSystem();
        fs.Seed(DeployConfig.PathFor(WorkingDir), """{ "host": "deploy@box", "port": 9000, "name": "shop", "waitForWork": "2m" }""");
        var runner = new FakeProcessRunner { CaptureHandler = Working(Captures(), always: Busy()) };
        var console = new StringConsole();
        var clock = new SteppedClock();
        var command = Waiting(Create(fs, runner, console), clock);

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Equal(TimeSpan.FromMinutes(2), clock.Elapsed);
        Assert.Equal("2m", DeployConfig.Load(fs, WorkingDir).WaitForWork);
    }

    [Fact]
    public async Task A_wait_for_work_that_is_no_duration_is_refused_before_anything_runs()
    {
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--wait-for-work", "soon"], CancellationToken.None);

        Assert.NotEqual(0, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("\"--wait-for-work\": \"soon\" isn't a duration", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("30", 30 * 60)]
    [InlineData("0", 0)]
    [InlineData("1h30m", 90 * 60)]
    [InlineData("90s", 90)]
    public void A_wait_for_work_is_whole_minutes_or_a_duration(string text, int seconds)
    {
        var read = DeployCommand.TryParseWorkWait("--wait-for-work", text, out var wait, out _);

        Assert.True(read);
        Assert.Equal(TimeSpan.FromSeconds(seconds), wait);
    }

    [Fact]
    public void The_running_image_is_asked_on_the_app_s_network_and_volume_and_runs_nothing_else()
    {
        var args = DockerCommands.BuildJobsBusyArguments("deploy@box", "demo", "demo.example.com", ["Rask__ConnectionStrings__App=Server=db"], "sha256:old");

        Assert.Equal(["-H", "ssh://deploy@box", "run", "--rm", "--name", "demo-jobs-busy", "--network", DeployCommand.Network], args.Take(8));
        Assert.Equal(["sha256:old", "rask", "jobs", "busy"], args.TakeLast(4));
        Assert.Contains("demo-data:/data", args);
        Assert.Contains("Rask__ConnectionStrings__App=Server=db", args);
        Assert.DoesNotContain("-p", args);
        Assert.DoesNotContain("--restart", args);
    }

    private static DeployCommand Waiting(DeployCommand command, SteppedClock clock)
    {
        command.Clock = clock;
        command.WorkSleep = clock.Pause;
        return command;
    }

    private static ProcessResult Busy() => new(DeployCommand.BusyExitCode, PrinterWork, "");

    private static bool IsBusyAsk(ProcessInvocation invocation) =>
        invocation.Arguments.Count > 3 && invocation.Arguments[^1] == "busy" && invocation.Arguments[^2] == "jobs";

    // The deploy flow's captures, with the running version's image and its `rask jobs busy` answers: in turn, or always one.
    private static Func<IReadOnlyList<string>, ProcessResult> Working(
        Func<IReadOnlyList<string>, ProcessResult> captures, Queue<ProcessResult>? answers = null, ProcessResult? always = null) => args =>
        args.Contains("{{.Image}}") ? new ProcessResult(0, "sha256:old\n", "")
        : args.Count > 3 && args[^1] == "busy" ? (answers is { Count: > 0 } ? answers.Dequeue() : always ?? new ProcessResult(0, "", ""))
        : captures(args);
}
