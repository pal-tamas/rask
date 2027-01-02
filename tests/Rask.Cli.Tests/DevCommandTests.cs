using System.Text.Json;
using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
///     <c>rask dev</c>'s argv and environment are both pure functions, asserted directly. The
///     environment matters as much as the argv: <c>dotnet watch</c> has no <c>--property</c> switch, so
///     the environment is the only way to reach the MSBuild property that stops a rude edit blocking on
///     an interactive prompt.
/// </summary>
public sealed class DevCommandTests
{
    private const string ServerCsproj = """<Project Sdk="Microsoft.NET.Sdk.Web"></Project>""";

    // ---- argv ----

    /// <summary>
    ///     What every watch session carries after <c>run</c>: the dev-session property each Rask package
    ///     expands for itself (see <see cref="Every_watch_session_is_a_dev_session" />).
    /// </summary>
    private const string Session = "--property:RaskDevSession=true";

    [Fact]
    public void Default_uses_dotnet_watch_run()
    {
        Assert.Equal(["watch", "run", Session], Args());
    }

    [Fact]
    public void Project_is_passed_to_watch()
    {
        Assert.Equal(
            ["watch", "--project", "src/App/App.csproj", "run", Session],
            Args(project: "src/App/App.csproj"));
    }

    [Fact]
    public void No_hot_reload_keeps_watching_and_is_a_watch_option()
    {
        // Previously this degraded to a plain `dotnet run`, which stopped watching entirely AND cleared
        // DOTNET_WATCH — turning off more framework behaviour than the flag's name claims. `--once` is
        // the honest name for that. The flag is a watch option, so it must precede `run`.
        Assert.Equal(["watch", "--no-hot-reload", "run", Session], Args(noHotReload: true));
    }

    [Fact]
    public void Once_runs_without_watching()
    {
        Assert.Equal(["run"], Args(once: true));
        Assert.Equal(["run", "--project", "App.csproj"], Args(project: "App.csproj", once: true));
    }

    [Fact]
    public void Launch_profile_is_a_watch_option_and_precedes_run()
    {
        Assert.Equal(["watch", "-lp", "Foo", "run", Session], Args(launchProfile: "Foo"));
    }

    [Fact]
    public void Non_interactive_is_added_when_there_is_no_terminal_to_prompt_on()
    {
        // Without it, watch's rude-edit prompt has nobody to answer it and blocks forever.
        Assert.Equal(["watch", "--non-interactive", "run", Session], Args(nonInteractive: true));
    }

    [Fact]
    public void Passthrough_is_appended_after_separator()
    {
        Assert.Equal(
            ["watch", "run", Session, "--", "--urls", "http://localhost:1234"],
            Args(passthrough: ["--urls", "http://localhost:1234"]));
    }

    [Fact]
    public void Passthrough_help_is_forwarded_to_the_app_not_swallowed()
    {
        Assert.Equal(["watch", "run", Session, "--", "--help"], Args(passthrough: ["--help"]));
    }

    [Fact]
    public void Watch_options_precede_run_and_passthrough_follows_the_separator()
    {
        // Position is the failure mode here, so assert the whole ordered list. The dev-session property is
        // a `dotnet run` option, so it follows `run` and precedes the separator.
        Assert.Equal(
            ["watch", "--project", "App.csproj", "--non-interactive", "--no-hot-reload", "-lp", "Dev", "run", Session, "--", "--flag"],
            Args("App.csproj", noHotReload: true, launchProfile: "Dev", nonInteractive: true, passthrough: ["--flag"]));
    }

    // ---- environment ----

    [Fact]
    public void Development_is_set_when_the_user_has_set_no_environment()
    {
        var env = Env(readEnv: _ => null);

        Assert.Equal("Development", env["ASPNETCORE_ENVIRONMENT"]);
    }

    [Fact]
    public void An_explicit_environment_is_never_clobbered()
    {
        var aspnet = Env(readEnv: k => k == "ASPNETCORE_ENVIRONMENT" ? "Staging" : null);
        var dotnet = Env(readEnv: k => k == "DOTNET_ENVIRONMENT" ? "Staging" : null);

        Assert.DoesNotContain("ASPNETCORE_ENVIRONMENT", aspnet.Keys);
        Assert.DoesNotContain("ASPNETCORE_ENVIRONMENT", dotnet.Keys);
    }

    [Fact]
    public void A_standalone_wasm_app_gets_no_aspnet_environment()
    {
        // There is no ASP.NET host in that template — the variable would be inert noise.
        Assert.DoesNotContain(
            "ASPNETCORE_ENVIRONMENT",
            Env(DevTemplateKind.WasmStandalone, readEnv: _ => null).Keys);
    }

    [Fact]
    public void A_wasm_hosted_app_does_get_one_because_it_runs_the_server_host()
    {
        Assert.Equal("Development", Env(DevTemplateKind.WasmHosted, readEnv: _ => null)["ASPNETCORE_ENVIRONMENT"]);
    }

    [Fact]
    public void Auto_restart_is_on_by_default_and_off_with_no_restart()
    {
        // HotReloadAutoRestart is an MSBuild property read from watch's design-time build; MSBuild picks
        // properties up from the environment, which is why this is set here and not as an argument.
        Assert.Equal("true", Env(restartOnRudeEdit: true)["HotReloadAutoRestart"]);
        Assert.DoesNotContain("HotReloadAutoRestart", Env(restartOnRudeEdit: false).Keys);
    }

    [Fact]
    public void The_urls_option_is_passed_on_as_ASPNETCORE_URLS()
    {
        Assert.Equal("http://localhost:5000", Env(urls: "http://localhost:5000")["ASPNETCORE_URLS"]);
        Assert.DoesNotContain("ASPNETCORE_URLS", Env().Keys);
    }

    // The https://<name>.test address comes the same way, from the overlay of the dev host.
    [Fact]
    public void An_address_is_told_to_dotnet_run_itself_as_the_launch_profile_beats_an_inherited_one()
    {
        var args = DotnetWatchInvocation.AnsweringAt(
            Args(project: "run/App.csproj", passthrough: ["--flag"]),
            new Dictionary<string, string> { ["ASPNETCORE_URLS"] = "https://127.0.0.1:443" });

        Assert.Equal(
            ["watch", "--project", "run/App.csproj", "run", "-e", "ASPNETCORE_URLS=https://127.0.0.1:443", Session, "--", "--flag"], args);
        Assert.Equal(Args(), DotnetWatchInvocation.AnsweringAt(Args(), Env()));
    }

    [Fact]
    public void The_environment_is_an_overlay_not_a_replacement()
    {
        // The child inherits PATH/HOME from the parent; the overlay must not try to carry them.
        var env = Env(readEnv: _ => null);

        Assert.DoesNotContain("PATH", env.Keys);
        Assert.DoesNotContain("HOME", env.Keys);
    }

    // ---- wiring ----

    [Fact]
    public async Task Execute_forwards_the_command_line_and_the_environment()
    {
        var (command, runner, _) = Build();

        var exit = await command.ExecuteAsync(["--", "--flag"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal("dotnet", runner.LastRun!.FileName);
        Assert.Contains("watch", runner.LastRun.Arguments);
        // Without this, the pure environment test proves nothing about the wiring.
        Assert.Equal("true", runner.LastRun.Environment!["HotReloadAutoRestart"]);
    }

    [Fact]
    public async Task Unknown_option_fails_without_running()
    {
        var (command, runner, _) = Build();

        var exit = await command.ExecuteAsync(["--bogus"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Dry_run_as_json_is_the_command_that_would_run_and_nothing_else()
    {
        var console = new StringConsole();
        var runner = new FakeProcessRunner();
        var command = new DevCommand(console, runner, SeededServer(), new FakeBrowserLauncher(), "/app");

        var exit = await command.ExecuteAsync(["--dry-run", "--json", "--urls", "http://localhost:5000"], CancellationToken.None);

        Assert.Equal(0, exit);
        using var document = JsonDocument.Parse(console.OutText);
        var root = document.RootElement;
        Assert.Equal("dotnet", root.GetProperty("command").GetString());
        var arguments = root.GetProperty("arguments").EnumerateArray().Select(a => a.GetString()).ToArray();
        Assert.Equal("watch", arguments[0]);
        Assert.Contains("run", arguments);
        Assert.Contains(Session, arguments);
        Assert.Equal(["run", "-e", "ASPNETCORE_URLS=http://localhost:5000"], arguments.SkipWhile(static a => a != "run").Take(3));
        Assert.Equal("/app", root.GetProperty("workingDirectory").GetString());
        Assert.Equal("http://localhost:5000", root.GetProperty("environment").GetProperty("ASPNETCORE_URLS").GetString());
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Json_without_a_dry_run_is_refused_before_anything_starts()
    {
        var console = new StringConsole();
        var runner = new FakeProcessRunner();
        var command = new DevCommand(console, runner, SeededServer(), new FakeBrowserLauncher(), "/app");

        var exit = await command.ExecuteAsync(["--json"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains("--json only applies to `rask dev --dry-run`.", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(console.OutText);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task No_project_anywhere_reports_it_without_running()
    {
        var console = new StringConsole();
        var command = new DevCommand(
            console, new FakeProcessRunner(), new FakeFileSystem(), new FakeBrowserLauncher(), "/app");

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("Couldn't find a .csproj", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_watch_session_tells_the_app_where_to_point_the_browser_for_build_status()
    {
        // The app stamps this URL onto every page it serves, so the browser still has it after the app
        // that served it is gone — which is exactly when a build failure needs reporting.
        var (command, runner, _) = Build();

        await command.ExecuteAsync([], CancellationToken.None);

        var url = runner.LastRun!.Environment![DevCommand.DevStatusEnvironmentVariable];

        // `localhost`, and it has to match what DevStatusServer actually BOUND: a listener bound
        // through localhost does not answer 127.0.0.1, so stamping the dotted form onto the page
        // would give the browser a status endpoint that refuses every poll. The spelling is also
        // what keeps `rask dev` from paying a 5s hostname-resolution timeout on every start.
        Assert.StartsWith("http://localhost:", url, StringComparison.Ordinal);
        Assert.EndsWith("/status", url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_one_shot_run_gets_no_status_server_because_nothing_will_rebuild()
    {
        var (command, runner, _) = Build();

        await command.ExecuteAsync(["--once"], CancellationToken.None);

        Assert.DoesNotContain(DevCommand.DevStatusEnvironmentVariable, runner.LastRun!.Environment!.Keys);
    }

    [Fact]
    public async Task Watch_output_is_read_and_reaches_the_status_endpoint()
    {
        var (command, runner, _) = Build();
        var error = "/app/A.cs(1,1): error CS0103: nope [/app/App.csproj]";
        runner.TeeLines = ["  Determining projects to restore...", error];

        // Asked while the run is still in flight: `rask dev` owns the status server for exactly as long
        // as it owns the child process, which is the correct lifetime and an untestable one from outside.
        var status = string.Empty;
        runner.DuringRunAsync = async env =>
        {
            using var client = new System.Net.Http.HttpClient();
            status = await client.GetStringAsync(env![DevCommand.DevStatusEnvironmentVariable]);
        };

        await command.ExecuteAsync([], CancellationToken.None);

        Assert.Contains("\"state\":\"failed\"", status, StringComparison.Ordinal);
        Assert.Contains("CS0103", status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Teed_output_still_reaches_the_terminal()
    {
        // Reading watch's output is what makes the status endpoint know anything — but redirecting a
        // stream to read it is exactly how a tool accidentally swallows the console the developer is
        // watching. Asserted against a real child process, because that is where it could break.
        var lines = new List<string>();
        // Synchronized: the two printers run concurrently, and the real sinks (Console.Out/Error) already
        // are. A bare StringWriter shared by both would be the test's own race, not the subject's.
        var buffer = new StringWriter();
        var terminal = TextWriter.Synchronized(buffer);
        var runner = new ProcessRunner(terminal, terminal);

        var exit = await runner.RunTeeAsync(
            "dotnet", ["--version"], null, lines.Add, CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.NotEmpty(lines);
        Assert.Contains(lines[0], buffer.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_observer_that_throws_does_not_truncate_the_terminal()
    {
        // The observer is a convenience over somebody else's output; it does not get to kill the printer.
        var buffer = new StringWriter();
        var terminal = TextWriter.Synchronized(buffer);
        var runner = new ProcessRunner(terminal, terminal);

        var exit = await runner.RunTeeAsync(
            "dotnet", ["--version"], null, _ => throw new InvalidOperationException("boom"), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.NotEmpty(buffer.ToString().Trim());
    }

    // ---- browser ----

    [Fact]
    public async Task Without_open_no_browser_is_launched()
    {
        var (command, _, browser) = Build();

        await command.ExecuteAsync([], CancellationToken.None);

        Assert.Empty(browser.Opened);
    }

    [Fact]
    public async Task Open_is_skipped_when_the_launch_profile_already_opens_one()
    {
        // dotnet watch honours launchBrowser itself and .NET 10 has no environment variable to suppress
        // it, so opening as well would just produce two tabs.
        var fs = SeededServer(launchBrowser: true);
        var console = new StringConsole();
        var browser = new FakeBrowserLauncher();
        var command = new DevCommand(console, new FakeProcessRunner(), fs, browser, "/app");

        await command.ExecuteAsync(["--open"], CancellationToken.None);

        Assert.Empty(browser.Opened);
        Assert.Contains("already opens a browser", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_open_never_launches_one()
    {
        var (command, _, browser) = Build();

        await command.ExecuteAsync(["--open", "--no-open"], CancellationToken.None);

        Assert.Empty(browser.Opened);
    }

    // ---- browser: the dev host name ----
    //
    // Driven through ResolveBrowserOpen rather than ExecuteAsync: standing a real dev host up means a
    // keychain, /etc/hosts and a packet filter, and the decision under test is a pure function of the
    // URL that setup handed back.

    [Fact]
    public void The_dev_host_name_opens_without_being_asked()
    {
        // The regression this pins (#1099): `--open` is opt-in, the server template shipped
        // "launchBrowser": true, so dotnet watch opened the profile's https://localhost:5001 and Rask
        // stood down. The certificate covers the NAME, so Safari refused the tab it landed on.
        var console = new StringConsole();
        var command = new DevCommand(console, new FakeProcessRunner(), SeededServer(), new FakeBrowserLauncher(), "/app");

        var url = command.ResolveBrowserOpen(
            Target(), open: false, noOpen: false, urls: null, devHostUrl: "https://appname.test");

        Assert.Equal("https://appname.test", url);
    }

    [Fact]
    public void No_open_still_wins_over_the_dev_host_name()
    {
        var console = new StringConsole();
        var command = new DevCommand(console, new FakeProcessRunner(), SeededServer(), new FakeBrowserLauncher(), "/app");

        var url = command.ResolveBrowserOpen(
            Target(), open: false, noOpen: true, urls: null, devHostUrl: "https://appname.test");

        Assert.Null(url);
    }

    [Fact]
    public void Without_a_dev_host_opening_is_still_opt_in()
    {
        // The other half of the default: a plain localhost run guesses its URL out of a launch profile,
        // so it keeps waiting to be asked.
        var console = new StringConsole();
        var command = new DevCommand(console, new FakeProcessRunner(), SeededServer(), new FakeBrowserLauncher(), "/app");

        Assert.Null(command.ResolveBrowserOpen(Target(), open: false, noOpen: false, urls: null));
    }

    [Fact]
    public void A_profile_that_opens_its_own_browser_still_stops_us_and_says_why()
    {
        // Two tabs every run is worse than one wrong one, and watch's launch cannot be suppressed from
        // the environment. An older scaffold lands on localhost instead — which the certificate now
        // covers — so the message names the trade rather than leaving it a mystery.
        var console = new StringConsole();
        var command = new DevCommand(console, new FakeProcessRunner(), SeededServer(), new FakeBrowserLauncher(), "/app");

        var url = command.ResolveBrowserOpen(
            Target(profileLaunchesBrowser: true), open: false, noOpen: false, urls: null,
            devHostUrl: "https://appname.test");

        Assert.Null(url);
        Assert.Contains("launchBrowser", console.OutText, StringComparison.Ordinal);
        Assert.Contains("https://appname.test", console.OutText, StringComparison.Ordinal);
    }

    private static DevTarget Target(bool profileLaunchesBrowser = false) =>
        new(DevTemplateKind.Server, "/app/App.csproj", "/app", "https://localhost:5001", profileLaunchesBrowser);

    [Theory]
    [InlineData(nameof(BrowserPlatform.MacOS), "open")]
    [InlineData(nameof(BrowserPlatform.Linux), "xdg-open")]
    [InlineData(nameof(BrowserPlatform.Windows), "cmd")]
    public void The_open_command_is_right_for_every_platform(string platformName, string expected)
    {
        var platform = Enum.Parse<BrowserPlatform>(platformName);

        // Takes the platform explicitly so all three branches are covered from any host OS — a test that
        // only exercises the developer's own platform covers a third of the matrix.
        var (fileName, args) = BrowserLauncher.CommandFor(platform, "https://example.test/a?x=1&y=2");

        Assert.Equal(expected, fileName);
        if (platform == BrowserPlatform.Windows)
        {
            // The empty window-title argument is required: without it a URL containing '&' is taken as
            // the title and nothing opens.
            Assert.Equal(["/c", "start", "", "https://example.test/a?x=1&y=2"], args);
        }
        else
        {
            Assert.Equal(["https://example.test/a?x=1&y=2"], args);
        }
    }

    /// <summary>
    ///     A watch session is a dev session, and says so with ONE property that each referenced package
    ///     expands for itself: the WASM host serves its client's <b>build</b> output (a published bundle is
    ///     trimmed, and trimming folds <c>MetadataUpdater.IsSupported</c> to false). The scaffolded
    ///     VS Code build task passes the same property, which is what keeps F5 and <c>rask dev</c> in step.
    /// </summary>
    [Fact]
    public void Every_watch_session_is_a_dev_session()
    {
        foreach (var kind in Enum.GetValues<DevTemplateKind>())
        {
            var args = Args(kind: kind);

            // --property:, not -p:, which is ambiguous with --project on `dotnet run`.
            Assert.Contains($"--property:{DevCommand.DevSessionProperty}=true", args);

            // The per-lane switches are the packages' own business now. Naming one here as well is exactly
            // how the command line and the scaffolded build task would start to disagree.
            Assert.DoesNotContain(args, a =>
                a.StartsWith("--property:RaskSpaBuild", StringComparison.Ordinal)
                || a.StartsWith("--property:RaskExternalDevServer", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_plain_run_is_not_a_dev_session()
    {
        // --once is a plain `dotnet run` against a real build — a published WASM bundle.
        Assert.DoesNotContain(
            Args(kind: DevTemplateKind.WasmHosted, once: true),
            a => a.Contains(DevCommand.DevSessionProperty, StringComparison.Ordinal));
    }

    [Fact]
    public void Without_hot_reload_a_wasm_hosted_app_keeps_its_published_bundle()
    {
        // Nothing to apply, so the published bundle is the honest thing to serve. Explicit, because an
        // explicit value is what beats the dev session's default in Rask.Spa.Hosting.props.
        var args = Args(kind: DevTemplateKind.WasmHosted, noHotReload: true);

        Assert.Contains($"--property:{DevCommand.DevSessionProperty}=true", args);
        Assert.Contains("--property:RaskSpaBuild=true", args);

        // …and only then: with hot reload on, the dev session's build output is exactly what is wanted.
        Assert.DoesNotContain("--property:RaskSpaBuild=true", Args(kind: DevTemplateKind.WasmHosted));
        Assert.DoesNotContain("--property:RaskSpaBuild=true", Args(kind: DevTemplateKind.Server, noHotReload: true));
    }

    // ---- helpers ----

    private static IReadOnlyList<string> Args(
        string? project = null,
        bool once = false,
        bool noHotReload = false,
        string? launchProfile = null,
        bool nonInteractive = false,
        IReadOnlyList<string>? passthrough = null,
        DevTemplateKind kind = DevTemplateKind.Server) =>
        DotnetWatchInvocation.BuildDotnetArguments(project, once, noHotReload, launchProfile, nonInteractive, passthrough ?? [], kind);

    private static IReadOnlyDictionary<string, string> Env(
        DevTemplateKind kind = DevTemplateKind.Server,
        bool restartOnRudeEdit = true,
        string? urls = null,
        Func<string, string?>? readEnv = null) =>
        DotnetWatchInvocation.BuildEnvironment(kind, restartOnRudeEdit, urls, readEnv ?? (_ => null));

    private static FakeFileSystem SeededServer(bool launchBrowser = false)
    {
        var fs = new FakeFileSystem();
        fs.Seed("/app/App.csproj", ServerCsproj);
        fs.Seed("/app/Properties/launchSettings.json", $$"""
            {
              "profiles": {
                "App": {
                  "commandName": "Project",
                  "launchBrowser": {{(launchBrowser ? "true" : "false")}},
                  "applicationUrl": "https://localhost:5001;http://localhost:5000"
                }
              }
            }
            """);
        return fs;
    }

    private static (DevCommand Command, FakeProcessRunner Runner, FakeBrowserLauncher Browser) Build()
    {
        var runner = new FakeProcessRunner { RunExitCode = 0 };
        var browser = new FakeBrowserLauncher();
        return (new DevCommand(new StringConsole(), runner, SeededServer(), browser, "/app"), runner, browser);
    }
}
