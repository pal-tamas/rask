using System.Net;
using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
/// <c>rask ci</c>: the sweep runs <c>ci-sweep.sh</c> on the box for this app and keeps its output in the job's summary;
/// the disk guard clears CI's leftovers over 70% and stops the job over 85%; the coverage floor only rises.
/// </summary>
public sealed class CiCommandTests
{
    private static FakeFileSystem App()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"billing"}""");
        return fs;
    }

    private static CiCommand Create(FakeFileSystem fs, FakeProcessRunner runner, StringConsole console, Dictionary<string, string>? environment = null) =>
        new(console, fs, runner, "/proj")
        {
            ReadEnvironment = name => environment?.GetValueOrDefault(name),
            CreateHttpClient = static () => new HttpClient(new Refusing()),
        };

    [Fact]
    public async Task Sweep_runs_the_box_script_for_this_app_and_keeps_its_output_in_the_summary()
    {
        var fs = App();
        var runner = new FakeProcessRunner { CaptureResult = new ProcessResult(0, "== before: 40G of 395G used (11%)\n", string.Empty) };
        var command = Create(fs, runner, new StringConsole(), new() { ["GITHUB_STEP_SUMMARY"] = "/runner/summary" });

        var exit = await command.ExecuteAsync(["sweep"], CancellationToken.None);

        Assert.Equal(0, exit);
        var ssh = Assert.Single(runner.Invocations, static i => i.FileName == "ssh").Arguments[^1];
        Assert.EndsWith(" ci-sweep '168h'", ssh, StringComparison.Ordinal);
        Assert.Contains("db='\\''billing'\\''", ssh, StringComparison.Ordinal);
        Assert.Contains("server='\\''mssql-billing'\\''", ssh, StringComparison.Ordinal);
        Assert.Contains("== before: 40G of 395G used (11%)", fs.ReadAllText("/runner/summary"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sweep_refuses_a_cache_age_that_is_no_number_of_hours()
    {
        var runner = new FakeProcessRunner();
        var command = Create(App(), runner, new StringConsole());

        var exit = await command.ExecuteAsync(["sweep", "--cache-age", "72h; rm -rf /"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task The_guard_clears_leftovers_over_70_percent_and_lets_the_job_go_on_when_that_was_enough()
    {
        var used = new Queue<int>([78, 64]);
        var runner = new FakeProcessRunner();
        var command = Create(App(), runner, new StringConsole());
        command.ReadUsedPercent = () => used.Dequeue();

        var exit = await command.ExecuteAsync(["disk", "guard", "--sweep"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, static i => i.FileName == "sh" && i.Arguments[^1] == CiCommand.TempCleanup);
        Assert.Contains(runner.Invocations, static i => i.FileName == "ssh" && i.Arguments[^1].EndsWith(" ci-sweep '72h'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_guard_stops_the_job_when_the_disk_is_still_over_85_percent()
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(App(), runner, console);
        command.ReadUsedPercent = static () => 91;

        var exit = await command.ExecuteAsync(["disk", "guard"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("::error::The box's / is 91% used", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, static i => i.FileName == "ssh");
    }

    [Fact]
    public async Task The_daily_check_only_warns()
    {
        var command = Create(App(), new FakeProcessRunner(), new StringConsole());
        command.ReadUsedPercent = static () => 83;

        var exit = await command.ExecuteAsync(["disk", "check"], CancellationToken.None);

        Assert.Equal(0, exit);
    }

    [Fact]
    public void Coverage_is_measured_from_the_reports_root_counters()
    {
        var cobertura = """<coverage lines-covered="751" lines-valid="1000" branches-covered="1" branches-valid="3"></coverage>""";

        var measured = CoverageFloor.Measure(cobertura);

        Assert.Equal(new Coverage(75.10m, 33.33m), measured);
        Assert.Equal(new Coverage(75.1m, 33.3m), measured.Floored);
    }

    [Fact]
    public void A_raised_floor_never_goes_down()
    {
        var floor = CoverageFloor.Read("line=80.0\nbranch=60.5\n");

        var raised = new Coverage(79.99m, 61.27m).Floored.AtLeast(floor);

        Assert.Equal("line=80.0\nbranch=61.2\n", CoverageFloor.Write(raised));
    }

    [Fact]
    public async Task A_coverage_check_under_the_floor_fails_the_job()
    {
        var fs = App();
        fs.Seed("/proj/TestResults/abc/coverage.cobertura.xml", "<coverage/>");
        fs.Seed("/proj/TestResults/coverage/Cobertura.xml", """<coverage lines-covered="70" lines-valid="100" branches-covered="9" branches-valid="10"/>""");
        fs.Seed("/proj/Shop.Tests/coverage.baseline", "line=75.0\nbranch=50.0\n");
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["coverage", "check", "TestResults", "Shop.Tests/coverage.baseline"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("::error::Coverage dropped under the floor: line 70.00% (floor 75.0%)", console.OutText, StringComparison.Ordinal);
    }

    /// <summary>A handler no test reaches GitHub through: a call that gets here fails loudly.</summary>
    private sealed class Refusing : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }
}
