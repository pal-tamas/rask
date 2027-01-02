using System.Net;
using System.Text;
using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
/// <c>rask ci</c> against a fake GitHub: the sweep of old artifacts and caches, the disk issue, the coverage check and
/// raise, and the command lines it refuses. The box (ssh, gh, dotnet) is the faked process runner.
/// </summary>
public sealed class CiCommandGitHubTests
{
    private static readonly Dictionary<string, string> Github = new()
    {
        ["GITHUB_REPOSITORY"] = "o/r",
        ["GITHUB_API_URL"] = "https://api.test/",
        ["GH_TOKEN"] = "secret",
        ["GITHUB_SERVER_URL"] = "https://github.test",
        ["GITHUB_RUN_ID"] = "99",
    };

    private static FakeFileSystem App(string deployJson = """{"host":"deploy@box","name":"billing"}""")
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", deployJson);
        return fs;
    }

    private static CiCommand Create(FakeFileSystem fs, FakeProcessRunner runner, StringConsole console, FakeGitHub? github = null, Dictionary<string, string>? environment = null) =>
        new(console, fs, runner, "/proj")
        {
            ReadEnvironment = name => environment?.GetValueOrDefault(name),
            CreateHttpClient = () => new HttpClient(github ?? new FakeGitHub((_, _) => (HttpStatusCode.InternalServerError, string.Empty))),
        };

    private static string Json(DateTimeOffset moment) => moment.ToString("O", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task The_sweep_removes_old_artifacts_and_caches_from_github_and_keeps_the_rest()
    {
        var old = Json(DateTimeOffset.UtcNow.AddDays(-30));
        var recent = Json(DateTimeOffset.UtcNow);
        var github = new FakeGitHub((method, url) => (method, url) switch
        {
            ("GET", var u) when u.Contains("/actions/artifacts?", StringComparison.Ordinal) && u.EndsWith("page=1", StringComparison.Ordinal) =>
                (HttpStatusCode.OK, $$"""{"artifacts":[{"id":1,"name":"old","expired":false,"created_at":"{{old}}"},{"id":2,"name":"gone","expired":true,"created_at":"{{old}}"},{"id":3,"name":"new","expired":false,"created_at":"{{recent}}"}]}"""),
            ("GET", var u) when u.Contains("/actions/caches?", StringComparison.Ordinal) && u.EndsWith("page=1", StringComparison.Ordinal) =>
                (HttpStatusCode.OK, $$"""{"actions_caches":[{"id":8,"key":"nuget-old","last_accessed_at":"{{old}}"},{"id":9,"key":"nuget-new","last_accessed_at":"{{recent}}"}]}"""),
            ("GET", var u) when u.Contains("/actions/caches?", StringComparison.Ordinal) => (HttpStatusCode.OK, """{"actions_caches":[]}"""),
            ("GET", _) => (HttpStatusCode.OK, """{"artifacts":[]}"""),
            _ => (HttpStatusCode.NoContent, string.Empty),
        });
        var console = new StringConsole();
        var runner = new FakeProcessRunner();

        var exit = await Create(App(), runner, console, github, Github).ExecuteAsync(["sweep", "--keep-days", "7", "--cache-age", "24h", "--host", "ops@box"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(["DELETE https://api.test/repos/o/r/actions/artifacts/1", "DELETE https://api.test/repos/o/r/actions/caches/8"], github.Requests.Where(static r => r.StartsWith("DELETE", StringComparison.Ordinal)));
        Assert.Contains("artifact old", console.OutText, StringComparison.Ordinal);
        Assert.Contains("cache nuget-old", console.OutText, StringComparison.Ordinal);
        Assert.EndsWith(" ci-sweep '24h'", Assert.Single(runner.Invocations, static i => i.FileName == "ssh").Arguments[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_github_that_answers_an_error_fails_the_sweep_but_the_box_was_swept()
    {
        var console = new StringConsole();
        var runner = new FakeProcessRunner();

        var exit = await Create(App(), runner, console, environment: Github).ExecuteAsync(["sweep"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("could not be swept", console.ErrorText, StringComparison.Ordinal);
        Assert.Single(runner.Invocations, static i => i.FileName == "ssh");
    }

    [Fact]
    public async Task Without_a_token_the_sweep_leaves_github_alone()
    {
        var github = new FakeGitHub((_, _) => (HttpStatusCode.OK, "{}"));
        var console = new StringConsole();

        var exit = await Create(App(), new FakeProcessRunner(), console, github).ExecuteAsync(["sweep"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(github.Requests);
        Assert.Contains("no GITHUB_REPOSITORY and token", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_box_that_fails_its_sweep_fails_the_command_and_its_error_is_shown()
    {
        var runner = new FakeProcessRunner { CaptureResult = new ProcessResult(1, "partial\n", "docker: gone\n") };
        var console = new StringConsole();

        var exit = await Create(App(), runner, console).ExecuteAsync(["sweep"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("partial", console.OutText, StringComparison.Ordinal);
        Assert.Contains("docker: gone", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_box_output_is_appended_to_a_summary_that_is_already_there()
    {
        var fs = App();
        fs.Seed("/runner/summary", "before\n");
        var runner = new FakeProcessRunner { CaptureResult = new ProcessResult(0, "swept\n", string.Empty) };

        await Create(fs, runner, new StringConsole(), environment: new() { ["GITHUB_STEP_SUMMARY"] = "/runner/summary" }).ExecuteAsync(["sweep"], CancellationToken.None);

        Assert.StartsWith("before\n### The box\n```\nswept\n```\n", fs.ReadAllText("/runner/summary"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"name":"billing"}""", "No box")]
    [InlineData("""{"host":"-oProxyCommand=x","name":"billing"}""", "ssh option")]
    [InlineData("""{"host":"deploy@box"}""", "names no app")]
    [InlineData("""{"host":"deploy@box","name":"billing","rehearsal":{"database":"Bad Name"}}""", "rehearsal.database")]
    public async Task A_sweep_without_a_usable_box_says_why_and_runs_nothing(string deployJson, string said)
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();

        var exit = await Create(App(deployJson), runner, console).ExecuteAsync(["sweep"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains(said, console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations);
    }

    [Theory]
    [InlineData("sweep", "--keep-days", "0")]
    [InlineData("sweep", "--keep-days", "401")]
    [InlineData("sweep", "--keep-days", "x")]
    [InlineData("sweep", "extra")]
    [InlineData("disk")]
    [InlineData("disk", "clean")]
    [InlineData("coverage", "check", "results")]
    [InlineData("coverage", "merge", "a", "b")]
    [InlineData("nothing")]
    [InlineData("sweep", "--unknown")]
    public async Task A_command_line_that_is_not_one_is_refused_before_anything_runs(params string[] args)
    {
        var runner = new FakeProcessRunner();

        var exit = await Create(App(), runner, new StringConsole()).ExecuteAsync(args, CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Without_an_action_the_command_is_refused()
    {
        var exit = await Create(App(), new FakeProcessRunner(), new StringConsole()).ExecuteAsync([], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
    }

    [Fact]
    public async Task A_full_disk_opens_one_issue_with_the_runs_link()
    {
        var github = new FakeGitHub((method, _) => method == "GET" ? (HttpStatusCode.OK, "[]") : (HttpStatusCode.Created, """{"number":12}"""));
        var runner = new FakeProcessRunner { CaptureResult = new ProcessResult(0, "Filesystem Size\n", string.Empty) };
        var console = new StringConsole();
        var command = Create(App(), runner, console, github, Github);
        command.ReadUsedPercent = static () => 83;

        var exit = await command.ExecuteAsync(["disk", "check"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("::warning::The box's / is 83% used", console.OutText, StringComparison.Ordinal);
        Assert.Contains("disk: opened #12", console.OutText, StringComparison.Ordinal);
        var post = Assert.Single(github.Bodies, static b => b.Contains("VPS disk almost full", StringComparison.Ordinal));
        Assert.Contains("https://github.test/o/r/actions/runs/99", post, StringComparison.Ordinal);
        Assert.Contains("Filesystem Size", post, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_issue_that_is_already_open_gets_a_comment_and_a_pull_request_of_that_title_is_not_it()
    {
        var github = new FakeGitHub((method, _) => method switch
        {
            "GET" => (HttpStatusCode.OK, """[{"number":3,"title":"VPS disk almost full","pull_request":{}},{"number":4,"title":"VPS disk almost full"}]"""),
            _ => (HttpStatusCode.Created, "{}"),
        });
        var console = new StringConsole();
        var command = Create(App(), new FakeProcessRunner(), console, github, Github);
        command.ReadUsedPercent = static () => 90;

        var exit = await command.ExecuteAsync(["disk", "guard"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("POST https://api.test/repos/o/r/issues/4/comments", github.Requests);
        Assert.Contains("disk: commented on #4", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_github_that_refuses_the_issue_is_said_and_the_job_decides_on_the_disk_alone()
    {
        var console = new StringConsole();
        var command = Create(App(), new FakeProcessRunner(), console, environment: Github);
        command.ReadUsedPercent = static () => 81;

        var exit = await command.ExecuteAsync(["disk", "check"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("the issue could not be raised", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(60, false)]
    [InlineData(70, false)]
    [InlineData(80, true)]
    [InlineData(85, true)]
    public async Task The_guard_cleans_only_over_70_percent_and_stops_only_over_85(int used, bool cleans)
    {
        var runner = new FakeProcessRunner();
        var command = Create(App(), runner, new StringConsole());
        command.ReadUsedPercent = () => used;

        var exit = await command.ExecuteAsync(["disk", "guard"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(cleans && used > CiCommand.CleanPercent, runner.Invocations.Any(static i => i.FileName == "sh"));
    }

    [Fact]
    public async Task A_guard_whose_sweep_fails_goes_on_with_a_warning()
    {
        var runner = new FakeProcessRunner { CaptureResult = new ProcessResult(1, string.Empty, "no\n") };
        var console = new StringConsole();
        var used = new Queue<int>([75, 75]);
        var command = Create(App(), runner, console);
        command.ReadUsedPercent = () => used.Dequeue();

        var exit = await command.ExecuteAsync(["disk", "guard", "--sweep"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("the box's sweep failed; going on", console.OutText, StringComparison.OrdinalIgnoreCase);
    }

    private static string Cobertura(int lines, int branches) =>
        $"""<coverage lines-covered="{lines}" lines-valid="100" branches-covered="{branches}" branches-valid="100"/>""";

    private static FakeFileSystem WithRun(string baseline = "line=70.0\nbranch=50.0\n", int lines = 80, int branches = 60)
    {
        var fs = App();
        fs.Seed("/proj/TestResults/a/coverage.cobertura.xml", "<coverage/>");
        fs.Seed("/proj/TestResults/coverage/Cobertura.xml", Cobertura(lines, branches));
        fs.Seed("/proj/Shop.Tests/coverage.baseline", baseline);
        return fs;
    }

    [Fact]
    public async Task A_coverage_check_over_the_floor_passes_and_says_the_floor_can_be_raised()
    {
        var fs = WithRun();
        fs.Seed("/proj/TestResults/coverage/SummaryGithub.md", "per class");
        var runner = new FakeProcessRunner();

        var exit = await Create(fs, runner, new StringConsole(), environment: new() { ["GITHUB_STEP_SUMMARY"] = "/runner/summary", ["GITHUB_RUN_ID"] = "55" })
            .ExecuteAsync(["coverage", "check", "TestResults", "Shop.Tests/coverage.baseline"], CancellationToken.None);

        var summary = fs.ReadAllText("/runner/summary");
        Assert.Equal(0, exit);
        Assert.Contains("The floor holds.", summary, StringComparison.Ordinal);
        Assert.Contains("rask ci coverage raise 55 Shop.Tests/coverage.baseline", summary, StringComparison.Ordinal);
        Assert.Contains("per class", summary, StringComparison.Ordinal);
        Assert.Equal("tool", runner.Invocations[0].Arguments[0]);
        Assert.Contains("-reports:/proj/TestResults/a/coverage.cobertura.xml", runner.Invocations[1].Arguments);
    }

    [Fact]
    public async Task A_coverage_check_with_no_baseline_holds_a_floor_of_zero_and_prints_to_the_console()
    {
        var fs = WithRun();
        var console = new StringConsole();

        var exit = await Create(fs, new FakeProcessRunner(), console).ExecuteAsync(["coverage", "check", "TestResults", "none.baseline"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("| line | 80.00% | 0.0% |", console.OutText, StringComparison.Ordinal);
        Assert.Contains("rask ci coverage raise <run-id> none.baseline", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_branch_under_its_floor_fails_even_when_the_lines_hold()
    {
        var console = new StringConsole();

        var exit = await Create(WithRun(branches: 40), new FakeProcessRunner(), console)
            .ExecuteAsync(["coverage", "check", "TestResults", "Shop.Tests/coverage.baseline"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("branch 40.00% (floor 50.0%)", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_test_run_that_left_no_coverage_fails_the_check()
    {
        var console = new StringConsole();

        var exit = await Create(App(), new FakeProcessRunner(), console).ExecuteAsync(["coverage", "check", "TestResults", "b"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("left no coverage", console.OutText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_merge_that_cannot_run_fails_the_check(int failing)
    {
        var calls = 0;
        var runner = new FakeProcessRunner { RunHandler = _ => calls++ == failing ? 1 : 0 };
        var console = new StringConsole();

        var exit = await Create(WithRun(), runner, console).ExecuteAsync(["coverage", "check", "TestResults", "Shop.Tests/coverage.baseline"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("reportgenerator could not merge", console.OutText, StringComparison.Ordinal);
    }

    private static FakeProcessRunner Download(FakeFileSystem fs, string? cobertura) => new()
    {
        RunHandler = args =>
        {
            if (cobertura is not null)
            {
                fs.Seed(Path.Combine(args[^1], "coverage", "Cobertura.xml"), cobertura);
            }

            return 0;
        },
    };

    [Fact]
    public async Task Raising_takes_the_runs_coverage_to_a_tenth_and_never_lowers_a_figure()
    {
        var fs = App();
        fs.Seed("/proj/Shop.Tests/coverage.baseline", "line=70.0\nbranch=65.0\n");
        var runner = Download(fs, Cobertura(80, 60).Replace("lines-covered=\"80\"", "lines-covered=\"803\"", StringComparison.Ordinal).Replace("lines-valid=\"100\"", "lines-valid=\"1000\"", StringComparison.Ordinal));
        var console = new StringConsole();

        var exit = await Create(fs, runner, console).ExecuteAsync(["coverage", "raise", "46581178757", "Shop.Tests/coverage.baseline"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal("line=80.3\nbranch=65.0\n", fs.ReadAllText("/proj/Shop.Tests/coverage.baseline"));
        Assert.Equal(["run", "download", "46581178757", "-n", "coverage"], runner.Invocations[0].Arguments.Take(5));
        Assert.Contains("line 70.0 -> 80.3, branch 65.0 -> 65.0", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Raising_a_missing_baseline_creates_it()
    {
        var fs = App();
        var runner = Download(fs, Cobertura(80, 60));

        var exit = await Create(fs, runner, new StringConsole()).ExecuteAsync(["coverage", "raise", "1", "new.baseline"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal("line=80.0\nbranch=60.0\n", fs.ReadAllText("/proj/new.baseline"));
    }

    [Fact]
    public async Task A_run_that_is_no_number_is_refused()
    {
        var runner = new FakeProcessRunner();

        var exit = await Create(App(), runner, new StringConsole()).ExecuteAsync(["coverage", "raise", "latest", "b"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task A_run_whose_artifact_cannot_be_downloaded_or_holds_no_report_fails_and_leaves_the_baseline()
    {
        var fs = App();
        fs.Seed("/proj/b", "line=70.0\nbranch=50.0\n");
        var console = new StringConsole();

        var noDownload = await Create(fs, new FakeProcessRunner { RunExitCode = 1 }, console).ExecuteAsync(["coverage", "raise", "1", "b"], CancellationToken.None);
        var noReport = await Create(fs, new FakeProcessRunner(), console).ExecuteAsync(["coverage", "raise", "1", "b"], CancellationToken.None);

        Assert.Equal([1, 1], [noDownload, noReport]);
        Assert.Contains("could not be downloaded", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("holds no Cobertura.xml", console.ErrorText, StringComparison.Ordinal);
        Assert.Equal("line=70.0\nbranch=50.0\n", fs.ReadAllText("/proj/b"));
    }

    [Fact]
    public void A_baseline_is_read_by_its_last_figures_and_a_missing_figure_is_zero()
    {
        Assert.Equal(new Coverage(81.5m, 0m), CoverageFloor.Read("# floor\nline=80.0\n line=81.5 \n"));
        Assert.Equal(default, CoverageFloor.Read(string.Empty));
    }

    [Fact]
    public void A_report_with_no_valid_lines_measures_zero()
    {
        Assert.Equal(default, CoverageFloor.Measure("<coverage/>"));
        Assert.Throws<System.Xml.XmlException>(() => CoverageFloor.Measure("not xml"));
    }

    /// <summary>A GitHub that answers each request from a function and records what was asked.</summary>
    private sealed class FakeGitHub(Func<string, string, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        private readonly List<string> _requests = [];
        private readonly List<string> _bodies = [];

        public IReadOnlyList<string> Requests => _requests;

        public IReadOnlyList<string> Bodies => _bodies;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            _requests.Add($"{request.Method} {url}");
            if (request.Content is not null)
            {
                _bodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            var (status, body) = answer(request.Method.Method, url);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
