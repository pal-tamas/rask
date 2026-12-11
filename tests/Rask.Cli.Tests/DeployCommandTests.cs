using System.Globalization;
using System.Text.RegularExpressions;
using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Tests;

public sealed partial class DeployCommandTests
{
    private const string WorkingDir = "/proj";

    [Theory]
    [InlineData("Rask:Litestream:ReplicaUrl=s3://bucket/app", "Rask__Litestream__ReplicaUrl=s3://bucket/app")]
    [InlineData("Rask__Mail__From=ops@shop.test", "Rask__Mail__From=ops@shop.test")]
    [InlineData("Rask:Jobs:Window=10:30", "Rask__Jobs__Window=10:30")]
    public void A_colon_env_key_reaches_the_container_as_double_underscores(string written, string passed)
    {
        var entry = written;

        var environment = DeployCommand.AsEnvironmentEntry(entry);

        Assert.Equal(passed, environment);
    }

    [Fact]
    public void No_example_names_a_connection_string_key_the_app_no_longer_reads()
    {
        // The app reads Rask:ConnectionStrings:<name>, and BuildRunArguments injects Rask__ConnectionStrings__App
        // (DeployDatabaseTests pins that). A top-level ConnectionStrings__App in an example is copy-pasteable and
        // silently ignored — the app starts on its default database and nobody finds out until the data is in
        // the wrong place. A plain Contains("ConnectionStrings__App") would accept exactly that, so the check is
        // for the prefix being absent.
        var command = new DeployCommand(new StringConsole(), new FakeFileSystem(), new FakeProcessRunner(), WorkingDir);

        var wrong = command.Examples.Where(example => UnprefixedConnectionString().IsMatch(example)).ToArray();

        Assert.Empty(wrong);
        Assert.Matches(UnprefixedConnectionString(), "rask deploy --env ConnectionStrings__App=Data Source=x.db");
        Assert.DoesNotMatch(UnprefixedConnectionString(), "rask deploy --env Rask__ConnectionStrings__App=Data Source=x.db");
    }

    [GeneratedRegex("(?<!Rask__)ConnectionStrings__")]
    private static partial Regex UnprefixedConnectionString();

    // ── Pure builders ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Build_arguments_target_the_remote_daemon_over_ssh()
    {
        var args = DockerCommands.BuildBuildArguments("deploy@box", "shop", "/proj/Dockerfile", "/proj");

        // Two tags: :current is what runs and what the next deploy moves aside to :previous, and :latest
        // is kept so the box still reads the way a person expects from `docker images`.
        Assert.Equal(
            ["-H", "ssh://deploy@box", "build", "-t", "shop:current", "-t", "shop:latest", "-f", "/proj/Dockerfile", "/proj"],
            args);
    }

    [Fact]
    public void Run_arguments_domain_mode_add_network_and_labels_no_published_port()
    {
        var args = DockerCommands.BuildRunArguments("deploy@box", "shop", "shop.example.com", "green", 8080, ["A=1"]);

        Assert.Equal(
        [
            "-H", "ssh://deploy@box", "run", "-d",
            "--log-opt", "max-size=10m", "--log-opt", "max-file=3", "--security-opt", "no-new-privileges",
            "--name", "shop-green", "--restart", "unless-stopped",
            "--network", "rask", "--label", "rask.managed=true", "--label", "rask.app=shop",
            "--label", "rask.domain=shop.example.com", "--label", "rask.color=green",
            "--label", "rask.port=8080",
            // Behind Caddy, so the app trusts its forwarded headers — port mode (below) is reached directly.
            "-e", "Rask__BehindProxy=true",
            // Emailed links point at the public domain, never at whatever Host a request claimed.
            "-e", "Rask__Auth__PublicOrigin=https://shop.example.com",
            // The environment, DB volume and connection string all come before the user env, so --env wins.
            "-e", "ASPNETCORE_ENVIRONMENT=Production",
            // The app's shutdown budget, cut from the default 30m stop budget the retiring `docker stop` waits for.
            "-e", "ASPNETCORE_SHUTDOWNTIMEOUTSECONDS=1795",
            "-v", "shop-data:/data", "-e", "Rask__ConnectionStrings__App=Data Source=/data/app.db",
            "-e", "Rask__ConnectionStrings__Logs=Data Source=/data/logs.db",
            "-e", "A=1", "shop:current",
        ], args);
    }

    [Fact]
    public void Run_arguments_port_mode_publish_the_host_port()
    {
        var args = DockerCommands.BuildRunArguments("deploy@box", "shop", domain: null, color: null, 9000, []);

        Assert.Equal(
        [
            "-H", "ssh://deploy@box", "run", "-d",
            "--log-opt", "max-size=10m", "--log-opt", "max-file=3", "--security-opt", "no-new-privileges",
            "--name", "shop", "--restart", "unless-stopped",
            "-p", "9000:8080",
            // Labelled but with no rask.domain, so the host inventory sees it and the proxy doesn't.
            "--label", "rask.managed=true", "--label", "rask.app=shop", "--label", "rask.port=8080",
            "-e", "ASPNETCORE_ENVIRONMENT=Production",
            // The app's shutdown budget, cut from the default 30m stop budget the retiring `docker stop` waits for.
            "-e", "ASPNETCORE_SHUTDOWNTIMEOUTSECONDS=1795",
            "-v", "shop-data:/data", "-e", "Rask__ConnectionStrings__App=Data Source=/data/app.db",
            "-e", "Rask__ConnectionStrings__Logs=Data Source=/data/logs.db",
            "shop:current",
        ], args);
    }

    [Fact]
    public void Stop_arguments_wait_for_the_stop_budget() =>
        // Built from the ladder, not a literal, so the deploy's wait and the budget the app is handed cannot drift.
        Assert.Equal(
            [
                "-H", "ssh://deploy@box", "stop", "-t",
                ((int)ShutdownBudget.DefaultStopTimeout.TotalSeconds).ToString(CultureInfo.InvariantCulture), "shop-blue"
            ],
            DockerCommands.BuildStopArguments("deploy@box", "shop-blue", ShutdownBudget.DefaultStopTimeout));

    [Theory]
    [InlineData(null, "blue")]
    [InlineData("green", "blue")]
    [InlineData("blue", "green")]
    public void The_next_color_toggles_between_blue_and_green(string? current, string expected) =>
        Assert.Equal(expected, CaddyRouting.NextColor(current));

    [Fact]
    public void The_label_listing_is_read_into_deployed_apps_and_no_value_is_normalized()
    {
        var apps = CaddyRouting.ParseDeployedApps("shop-blue\tshop\tshop.example.com\tblue\t8080\napi\tapi\t<no value>\t<no value>\t9000\n");

        Assert.Equal(2, apps.Count);
        Assert.Equal(new DeployedApp("shop-blue", "shop", "shop.example.com", "blue", 8080), apps[0]);
        Assert.Equal(new DeployedApp("api", "api", string.Empty, string.Empty, 9000), apps[1]);
    }

    [Fact]
    public void The_routing_map_forces_the_deploying_app_to_its_new_container_and_keeps_the_others()
    {
        IReadOnlyList<DeployedApp> apps =
        [
            new("shop-blue", "shop", "shop.example.com", "blue", 8080),
            new("demo-blue", "demo", "demo.example.com", "blue", 8080),
        ];

        var map = CaddyRouting.BuildRoutingMap(apps, "demo", "demo.example.com", new RouteTarget("demo-green", 8080));

        Assert.Equal(new RouteTarget("demo-green", 8080), map["demo.example.com"]); // deploying app → new container
        Assert.Equal(new RouteTarget("shop-blue", 8080), map["shop.example.com"]);  // other app kept
    }

    [Fact]
    public void The_routing_map_skips_port_mode_apps_without_a_domain()
    {
        IReadOnlyList<DeployedApp> apps = [new("api", "api", string.Empty, string.Empty, 8080)];

        var map = CaddyRouting.BuildRoutingMap(apps, "demo", "demo.example.com", new RouteTarget("demo-blue", 8080));

        Assert.Single(map);
        Assert.False(map.ContainsKey(string.Empty));
    }

    [Fact]
    public void The_caddyfile_has_a_block_per_route()
    {
        var caddyfile = CaddyRouting.BuildCaddyfile(new SortedDictionary<string, RouteTarget>(StringComparer.Ordinal)
        {
            ["demo.example.com"] = new RouteTarget("demo-green", 8080),
            ["shop.example.com"] = new RouteTarget("shop-blue", 8080),
        });

        Assert.Equal(
            "demo.example.com {\n\tencode zstd gzip\n\treverse_proxy demo-green:8080\n}\n\nshop.example.com {\n\tencode zstd gzip\n\treverse_proxy shop-blue:8080\n}\n",
            caddyfile);
    }

    [Theory]
    [InlineData("MyApp", "myapp")]
    [InlineData("My.Cool_App", "my.cool_app")]
    [InlineData("Company RaskServer", "company-raskserver")]
    [InlineData("--weird--", "weird")]
    public void An_app_name_becomes_a_docker_safe_container_slug(string input, string expected) =>
        Assert.Equal(expected, DeployCommand.ToContainerSlug(input));

    // ── Orchestration (via the process/file seam) ───────────────────────────────────────────────────

    private static DeployCommand Create(FakeFileSystem fs, FakeProcessRunner runner, StringConsole console)
    {
        fs.Seed("/proj/Dockerfile", "FROM scratch");
        FakeProxy.Wire(runner, fs);
        return new DeployCommand(console, fs, runner, WorkingDir)
        {
            ReadinessDelay = TimeSpan.Zero,
            ReadinessAttempts = 1,
            // Zeroed so the suite doesn't actually sleep; the real default is asserted separately.
            PreStopDrainDelay = TimeSpan.Zero,
            LockPollDelay = TimeSpan.Zero,
        };
    }

    /// <summary>
    /// A host that's already set up, as the probe would report it. Every deploy test that isn't
    /// *about* host setup starts from one, so the bootstrap path stays a no-op and the assertions are
    /// about deploying.
    /// </summary>
    internal const string ReadyHostProbe = """
        user=deploy
        uid=1000
        systemd=yes
        docker=yes
        dockerok=yes
        dockergroup=yes
        sudo=yes
        apt=yes
        ufw=yes
        ufwactive=active
        sshinclude=yes
        sshdread=yes
        sshport=22
        sshrootlogin=no
        sshpasswordauth=no
        sshkbdauth=no
        end=ok
        """;

    /// <summary>The command's own option schema — the same one --help and completion render from.</summary>
    private static ArgumentSchema Schema() =>
        new DeployCommand(new StringConsole(), new FakeFileSystem(), new FakeProcessRunner(), WorkingDir).OptionSchema!;

    /// <summary>Either host-setup gate: docker-capable before the risky steps, reachable after.</summary>
    internal static bool IsHostVerify(IReadOnlyList<string> args) =>
        args.Count > 0
        && (string.Equals(args[^1], HostSetup.VerifyScript, StringComparison.Ordinal)
            || string.Equals(args[^1], HostSetup.ReachableScript, StringComparison.Ordinal));

    /// <summary>The host probe is the ssh invocation whose last argument is the probe script.</summary>
    /// <summary>What docker answers for a tag that names no image — told apart from a host it could not reach.</summary>
    internal static readonly ProcessResult NoSuchImage = new(1, string.Empty, "Error response from daemon: No such image: shop:previous");

    internal static bool IsHostProbe(IReadOnlyList<string> args) =>
        args.Count > 0 && string.Equals(args[^1], HostProbe.ProbeScript, StringComparison.Ordinal);

    /// <summary>A capture handler for the deploy flow: a ready host, a given `docker ps` listing, container up.</summary>
    private static Func<IReadOnlyList<string>, ProcessResult> Captures(string psListing = "") => args =>
        IsHostProbe(args) ? new ProcessResult(0, ReadyHostProbe, string.Empty)
        : args.Contains("ps") ? new ProcessResult(0, psListing, string.Empty)
        : args.Contains("inspect") ? new ProcessResult(0, "true\n", string.Empty)
        : new ProcessResult(0, string.Empty, string.Empty);

    [Fact]
    public async Task Missing_host_fails_without_touching_docker()
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("--host", console.ErrorText);
    }

    [Fact]
    public async Task Missing_dockerfile_points_at_rask_new_docker()
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        // No Dockerfile seeded.
        var command = new DeployCommand(console, new FakeFileSystem(), runner, WorkingDir);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("--docker", console.ErrorText);
    }

    [Theory]
    [InlineData("--name", "Unknown option '--name'.")]
    [InlineData("-n", "Unknown option '-n'.")]
    public async Task The_app_is_named_with_app_and_the_old_name_flag_is_an_unknown_option(string retired, string error)
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", retired, "shop", "--dry-run"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains(error, console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("Run 'rask deploy --help' for details.", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void Deploy_and_db_spell_the_app_and_the_host_the_same_way()
    {
        var db = new DbCommand(new StringConsole(), new FakeFileSystem(), new FakeProcessRunner(), WorkingDir).OptionSchema!;

        var deploy = Schema();

        foreach (var option in new[] { "app", "host" })
        {
            var ours = Assert.Single(deploy.Declared, o => o.LongName == option);
            var theirs = Assert.Single(db.Declared, o => o.LongName == option);
            Assert.Equal(theirs.ValueHint, ours.ValueHint);
            Assert.Equal(theirs.ShortName, ours.ShortName);
        }
    }

    [Fact]
    public async Task Dry_run_prints_commands_and_runs_nothing()
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "shop.example.com", "--app", "shop", "--dry-run"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("docker -H ssh://deploy@box build -t shop:current -t shop:latest", console.OutText);
        Assert.Contains("caddy reload", console.OutText);
    }

    [Fact]
    public async Task Port_mode_publishes_the_port_and_persists_config()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, i => !i.Captured && i.Arguments.Contains("-p") && i.Arguments.Contains("9000:8080"));
        var config = DeployConfig.Load(fs, WorkingDir);
        Assert.Equal("deploy@box", config.Host);
        Assert.Equal(9000, config.Port);
    }

    /// <summary>
    ///     Port mode stops the old container before starting the new one, so a bad image used to leave the
    ///     box serving nothing at all. The old container is now held — stopped and kept as shop-held — and
    ///     started again, as it was, when the new one does not pass its gate; the new one is kept as shop-failed.
    /// </summary>
    [Fact]
    public async Task Port_mode_starts_the_held_container_again_when_the_health_gate_fails()
    {
        var fs = new FakeFileSystem();
        var restarted = false;
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Captures(),
            // The probe fails for the new container, and answers once the held one is started again.
            RunHandler = args =>
            {
                restarted |= args.Contains("start");
                return args.Contains("curlimages/curl:8.24.0") && !restarted ? 1 : 0;
            },
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(1, exit);
        var all = runner.Invocations.ToList();
        var held = all.FindIndex(static i => i.Arguments is [.., "rename", "shop", "shop-held"]);
        var parked = all.FindIndex(static i => i.Arguments is [.., "rename", "shop", "shop-failed"]);
        var back = all.FindIndex(static i => i.Arguments is [.., "rename", "shop-held", "shop"]);
        var started = all.FindIndex(static i => i.Arguments is [.., "start", "shop"]);
        Assert.True(held >= 0 && held < parked && parked < back && back < started, "held, the new one parked, the held one back under its name");
        Assert.DoesNotContain(all, static i => i.Arguments.Contains("shop:previous") && i.Arguments.Contains("-p"));
        Assert.Contains("serving again on port 9000", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Port_mode_says_so_when_there_is_no_previous_version_to_fall_back_to()
    {
        var fs = new FakeFileSystem();
        var created = false;
        var runner = new FakeProcessRunner
        {
            // A first deploy: nothing named shop runs until this deploy starts it.
            CaptureHandler = args =>
                IsHostProbe(args) ? new ProcessResult(0, ReadyHostProbe, string.Empty)
                : args.Contains("ps") ? new ProcessResult(0, string.Empty, string.Empty)
                : args.Contains("inspect") && !created ? new ProcessResult(1, string.Empty, "Error: No such object: shop")
                : args.Contains("inspect") ? new ProcessResult(0, "true\n", string.Empty)
                : new ProcessResult(0, string.Empty, string.Empty),
            RunHandler = args =>
            {
                created |= args.Contains("-p");
                return args.Contains("curlimages/curl:8.24.0") || (args.Contains("stop") && !created) ? 1 : 0;
            },
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("no previous version to fall back to", console.ErrorText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("rename") && i.Arguments.Contains("shop-held"));
        Assert.DoesNotContain(runner.Invocations, static i => i.Arguments.Contains("shop:previous") && i.Arguments.Contains("-p"));
    }

    [Fact]
    public async Task Port_mode_persists_env_file_and_project_for_the_next_deploy()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/src/Shop/Dockerfile", "FROM scratch"); // --project points here
        fs.Seed("/proj/.env.prod", "DB=postgres\n");
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--project", "src/Shop", "--env-file", "/proj/.env.prod"], CancellationToken.None);

        Assert.Equal(0, exit);
        var config = DeployConfig.Load(fs, WorkingDir);
        Assert.Equal("/proj/.env.prod", config.EnvFile); // remembered, not dropped
        Assert.Equal("src/Shop", config.Project);
    }

    [Fact]
    public async Task Dry_run_hides_env_file_secret_values()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.env.prod", "DB_PASSWORD=s3cr3t\n");
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--env-file", "/proj/.env.prod", "--dry-run"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain("s3cr3t", console.OutText);         // the secret value is never printed
        Assert.Contains("DB_PASSWORD=…", console.OutText);        // the key is shown, redacted
    }

    [Fact]
    public async Task Port_with_domain_is_rejected()
    {
        var console = new StringConsole();
        var runner = new FakeProcessRunner();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "app.example.com", "--port", "9000"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("--port doesn't apply with --domain", console.ErrorText);
    }

    [Fact]
    public async Task Port_with_a_remembered_domain_is_rejected_with_guidance()
    {
        var fs = new FakeFileSystem();
        new DeployConfig { Host = "deploy@box", Name = "shop", Domain = "app.example.com" }.Save(fs, WorkingDir);
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["--port", "9000"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains(".rask/deploy.json", console.ErrorText);
    }

    [Fact]
    public async Task Blue_green_frees_the_target_color_name_before_starting_it()
    {
        var fs = new FakeFileSystem();
        // A prior deploy left BOTH colors behind (e.g. a failed reload); current is green → new is blue.
        var runner = new FakeProcessRunner { CaptureHandler = Captures("demo-green\tdemo\tdemo.example.com\tgreen\n") };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var runs = runner.Invocations.Where(i => !i.Captured).ToList();
        int FreeNew = runs.FindIndex(i => i.Arguments is ["-H", "ssh://deploy@box", "rm", "-f", "demo-blue"]);
        int StartNew = runs.FindIndex(i => i.Arguments.Contains("run") && i.Arguments.Contains("demo-blue"));
        Assert.True(FreeNew >= 0 && StartNew >= 0 && FreeNew < StartNew, "the target-color name is removed before it is started");
    }

    [Fact]
    public async Task A_connection_string_in_the_users_env_file_suppresses_the_default()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.env.prod", "Rask__ConnectionStrings__App=Server=db;Database=shop\n");
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--env-file", "/proj/.env.prod"], CancellationToken.None);

        Assert.Equal(0, exit);
        var run = runner.Invocations.First(i => !i.Captured && i.Arguments.Contains("run") && i.Arguments.Contains("-d"));
        var written = fs.Written[Path.GetFullPath(run.Arguments[run.Arguments.ToList().IndexOf("--env-file") + 1])];
        Assert.DoesNotContain(run.Arguments, a => a.StartsWith("Rask__ConnectionStrings__App=", StringComparison.Ordinal));
        Assert.Contains("Rask__ConnectionStrings__App=Server=db;Database=shop", written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Env_flags_and_env_file_both_reach_the_container()
    {
        // --env-file lines (comments and blanks skipped) and repeated --env flags are merged into the one
        // runtime environment, which is handed to docker through a file rather than the command line.
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.env.prod", "# comment\nDB=postgres\n\nTOKEN=abc\n");
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--env-file", "/proj/.env.prod", "--env", "EXTRA=1"], CancellationToken.None);

        Assert.Equal(0, exit);
        var run = runner.Invocations.First(i => !i.Captured && i.Arguments.Contains("run") && i.Arguments.Contains("-d"));
        var written = fs.Written[Path.GetFullPath(run.Arguments[run.Arguments.ToList().IndexOf("--env-file") + 1])];

        Assert.Contains("DB=postgres", written, StringComparison.Ordinal);
        Assert.Contains("TOKEN=abc", written, StringComparison.Ordinal);
        Assert.Contains("EXTRA=1", written, StringComparison.Ordinal);
        Assert.DoesNotContain("# comment", written, StringComparison.Ordinal);

        // It carries the secrets, and the temp dir is shared with every user of the machine.
        var envFiles = fs.Written.Keys.Where(k => k.EndsWith(".env", StringComparison.Ordinal) && k.Contains("rask-shop-", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(envFiles);
        Assert.All(envFiles, k => Assert.Contains(k, fs.SecretFiles));
    }

    [Fact]
    public async Task Bad_env_is_rejected()
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--env", "NOEQUALS"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("KEY=VALUE", console.ErrorText);
    }

    [Fact]
    public async Task Domain_deploy_writes_only_its_own_proxy_file_and_moves_it_into_place()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = OnFragmentLayout(Captures("shop-blue\tshop\tshop.example.com\tblue\n")) };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var caddyfile = TheCaddyfile(fs);
        Assert.Equal("demo.example.com {\n\tencode zstd gzip\n\treverse_proxy demo-blue:8080\n}\n", caddyfile);
        var runs = runner.Invocations.Where(i => !i.Captured).Select(i => i.Arguments).ToList();
        Assert.DoesNotContain(runs, args => args.Any(arg => arg.Contains("shop.caddy", StringComparison.Ordinal)));

        // Copied in beside the live file, then moved over it — Caddy never reads half of one.
        var copy = runs.Single(args => args.Contains("cp"));
        Assert.StartsWith("rask-caddy:/data/rask/sites/demo.caddy.tmp-", copy[^1], StringComparison.Ordinal);
        Assert.Contains(runs, args => args.SequenceEqual(ProxyCommands.BuildProxyMoveArguments("deploy@box", copy[^1]["rask-caddy:".Length..], "/data/rask/sites/demo.caddy")));

        // Unguessable and owner-only, so no other user of the machine can plant one first.
        var path = fs.Written.Keys.Single(k => k.EndsWith(".caddy", StringComparison.Ordinal));
        Assert.DoesNotContain("rask-demo.caddy", path, StringComparison.Ordinal);
        Assert.Contains(path, fs.SecretFiles);
    }

    /// <summary>A box already on one proxy file per app: its base Caddyfile imports them.</summary>
    internal static Func<IReadOnlyList<string>, ProcessResult> OnFragmentLayout(Func<IReadOnlyList<string>, ProcessResult> captures) => args =>
        args.SequenceEqual(ProxyCommands.BuildProxyReadArguments("deploy@box", CaddySites.BasePath))
            ? new ProcessResult(0, CaddySites.BaseCaddyfile, string.Empty)
            : captures(args);

    [Fact]
    public async Task Blue_green_starts_new_reloads_then_removes_old_in_order()
    {
        var fs = new FakeFileSystem();
        // demo is already deployed on blue → the redeploy must go to green.
        var runner = new FakeProcessRunner { CaptureHandler = Captures("demo-blue\tdemo\tdemo.example.com\tblue\n") };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var runs = runner.Invocations.Where(i => !i.Captured).ToList();
        int StartNew = runs.FindIndex(i => i.Arguments.Contains("run") && i.Arguments.Contains("demo-green"));
        int Reload = runs.FindIndex(i => i.Arguments.Contains("reload"));
        int StopOld = runs.FindIndex(i =>
            i.Arguments.SequenceEqual(DockerCommands.BuildStopArguments("deploy@box", "demo-blue", ShutdownBudget.DefaultStopTimeout)));
        int RemoveOld = runs.FindIndex(i => i.Arguments is ["-H", "ssh://deploy@box", "rm", "-f", "demo-blue"]);

        Assert.True(StartNew >= 0 && Reload >= 0 && StopOld >= 0 && RemoveOld >= 0);
        Assert.True(StartNew < Reload, "new container must start before Caddy is reloaded");
        Assert.True(Reload < StopOld, "the old container is retired only after the switch");
        // Graceful stop (SIGTERM → Litestream flush + WAL checkpoint) before the force-remove, so the last
        // writes reach the replica instead of being SIGKILLed.
        Assert.True(StopOld < RemoveOld, "the old container is stopped gracefully before it's removed");
    }

    [Fact]
    public void The_pre_stop_pause_defaults_to_the_ladder_value()
    {
        // The suite zeroes this so it doesn't sleep, which is exactly how a test-only default leaks into
        // production unnoticed — so assert the real one on a plainly-constructed command.
        var command = new DeployCommand(new StringConsole(), new FakeFileSystem(), new FakeProcessRunner(), WorkingDir);

        Assert.Equal(TimeSpan.FromSeconds(ShutdownBudget.PreStopDrainSeconds), command.PreStopDrainDelay);
        Assert.True(command.PreStopDrainDelay > TimeSpan.Zero,
            "without a pause, a request Caddy is writing onto a pooled connection to the old color when "
            + "SIGTERM lands becomes a 502 — lb_try_duration is 0, so it is not retried");
    }

    [Fact]
    public async Task New_container_that_never_comes_up_leaves_the_old_one_serving()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            // ps returns the existing blue; inspect reports the new container never became Running.
            CaptureHandler = args =>
                IsHostProbe(args) ? new ProcessResult(0, ReadyHostProbe, string.Empty)
                : args.Contains("ps") ? new ProcessResult(0, "demo-blue\tdemo\tdemo.example.com\tblue\n", string.Empty)
                : args.Contains("inspect") ? new ProcessResult(0, "false\n", string.Empty)
                : new ProcessResult(0, string.Empty, string.Empty),
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        var runs = runner.Invocations.Where(i => !i.Captured).ToList();
        Assert.Contains(runs, i => i.Arguments is ["-H", "ssh://deploy@box", "rm", "-f", "demo-green"]); // failed new removed
        Assert.DoesNotContain(runs, i => i.Arguments.Contains("reload"));                                 // never switched traffic
        Assert.DoesNotContain(runs, i => i.Arguments is ["-H", "ssh://deploy@box", "rm", "-f", "demo-blue"]); // old kept
    }

    [Fact]
    public async Task Config_is_reused_on_a_bare_redeploy()
    {
        var fs = new FakeFileSystem();
        new DeployConfig { Host = "deploy@box", Name = "shop", Port = 9000 }.Save(fs, WorkingDir);
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("ssh://deploy@box") && i.Arguments.Contains("build"));
        Assert.Contains(runner.Invocations, i => !i.Captured && i.Arguments.Contains("9000:8080"));
    }

    // ── HTTP health check ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void The_health_check_probes_over_the_container_network_namespace()
    {
        var args = DockerCommands.BuildHealthCheckArguments("deploy@box", "shop-green", "/health");

        Assert.Equal(
        [
            "-H", "ssh://deploy@box", "run", "--rm", "--network", "container:shop-green",
            "curlimages/curl:8.24.0", "-fsS", "-m", "5", "http://localhost:8080/health",
        ], args);
    }

    [Fact]
    public void The_health_check_uses_the_custom_path()
    {
        var args = DockerCommands.BuildHealthCheckArguments("deploy@box", "shop", "/ready");

        Assert.Contains("http://localhost:8080/ready", args);
    }

    [Fact]
    public async Task Blue_green_probes_http_health_before_switching_traffic()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures("demo-blue\tdemo\tdemo.example.com\tblue\n") };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(0, exit);
        var runs = runner.Invocations.Where(i => !i.Captured).ToList();
        int Probe = runs.FindIndex(i => i.Arguments.Contains("curlimages/curl:8.24.0"));
        int Reload = runs.FindIndex(i => i.Arguments.Contains("reload"));
        Assert.True(Probe >= 0, "the app is probed over HTTP");
        Assert.True(Reload >= 0 && Probe < Reload, "readiness is confirmed before Caddy is reloaded");
        Assert.Contains("container:demo-green", runs[Probe].Arguments); // the NEW color is probed
    }

    [Fact]
    public async Task Failed_health_check_removes_the_new_container_and_keeps_the_old_serving()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Captures("demo-blue\tdemo\tdemo.example.com\tblue\n"), // running=true
            RunHandler = args => args.Contains("curlimages/curl:8.24.0") ? 1 : 0,   // the probe fails
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo"], CancellationToken.None);

        Assert.Equal(1, exit);
        var runs = runner.Invocations.Where(i => !i.Captured).ToList();
        Assert.Contains(runs, i => i.Arguments is ["-H", "ssh://deploy@box", "rm", "-f", "demo-green"]);       // new removed
        Assert.DoesNotContain(runs, i => i.Arguments.Contains("reload"));                                     // never switched
        Assert.DoesNotContain(runs, i => i.Arguments is ["-H", "ssh://deploy@box", "rm", "-f", "demo-blue"]); // old kept
        Assert.Contains("health check", console.ErrorText);
        Assert.Contains("--no-health-check", console.ErrorText);
    }

    [Fact]
    public async Task No_health_check_skips_the_probe_and_is_remembered()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures("demo-blue\tdemo\tdemo.example.com\tblue\n") };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo", "--no-health-check"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain(runner.Invocations, i => !i.Captured && i.Arguments.Contains("curlimages/curl:8.24.0"));
        Assert.True(DeployConfig.Load(fs, WorkingDir).HealthCheckDisabled);
    }

    [Fact]
    public async Task Custom_health_path_reaches_the_probe_and_is_remembered()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures("demo-blue\tdemo\tdemo.example.com\tblue\n") };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--domain", "demo.example.com", "--app", "demo", "--health-path", "/ready"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("http://localhost:8080/ready"));
        Assert.Equal("/ready", DeployConfig.Load(fs, WorkingDir).HealthPath);
    }

    [Fact]
    public async Task Health_path_with_no_health_check_is_rejected()
    {
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--no-health-check", "--health-path", "/ready"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains("--health-path doesn't apply", console.ErrorText);
    }

    [Fact]
    public async Task Dry_run_shows_the_health_probe_and_omits_it_when_disabled()
    {
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), new FakeProcessRunner(), console);

        await command.ExecuteAsync(["--host", "deploy@box", "--domain", "shop.example.com", "--app", "shop", "--dry-run"], CancellationToken.None);

        Assert.Contains("container:shop-blue curlimages/curl:8.24.0", console.OutText);

        var offConsole = new StringConsole();
        var offCommand = Create(new FakeFileSystem(), new FakeProcessRunner(), offConsole);

        await offCommand.ExecuteAsync(["--host", "deploy@box", "--domain", "shop.example.com", "--app", "shop", "--no-health-check", "--dry-run"], CancellationToken.None);

        Assert.DoesNotContain("container:shop-blue curlimages/curl", offConsole.OutText);
    }

    [Fact]
    public async Task Port_mode_failed_health_check_reports_and_dumps_logs()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner
        {
            CaptureHandler = Captures(),                                            // ready host, container running
            RunHandler = args => args.Contains("curlimages/curl:8.24.0") ? 1 : 0,   // the probe fails
        };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("logs"));
        Assert.Contains("health check", console.ErrorText);
    }

    // ── Host setup (see HostSetupTests for the bootstrap flow itself) ───────────────────────────────

    /// <summary>A bare VPS: root over SSH and nothing else.</summary>
    private const string BareHostProbe = """
        user=root
        uid=0
        systemd=yes
        docker=no
        dockerok=no
        dockergroup=no
        sudo=root
        apt=yes
        ufw=no
        ufwactive=
        sshinclude=yes
        sshdread=yes
        sshport=22
        sshrootlogin=yes
        sshpasswordauth=yes
        sshkbdauth=yes
        end=ok
        """;

    [Fact]
    public async Task Setting_up_a_bare_box_remembers_the_new_login_not_the_one_we_were_given()
    {
        // The deploy user replaces root, and root SSH is then disabled — so persisting "root@box"
        // would break every later deploy.
        var fs = new FakeFileSystem();
        var console = new StringConsole { InputLines = ["y"] };
        var runner = new FakeProcessRunner
        {
            CaptureHandler = args =>
                IsHostProbe(args) ? new ProcessResult(0, BareHostProbe, string.Empty)
                : args.Contains("inspect") ? new ProcessResult(0, "true\n", string.Empty)
                : IsHostVerify(args) ? new ProcessResult(0, "rask-ok\n", string.Empty)
                : new ProcessResult(0, string.Empty, string.Empty),
        };
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "root@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("\"host\": \"deploy@box\"", fs.ReadAllText("/proj/.rask/deploy.json"), StringComparison.Ordinal);
        // And the deploy itself must have gone to the new login too.
        Assert.Contains(runner.Invocations, i => i.FileName == "docker" && i.Arguments.Contains("ssh://deploy@box"));
        Assert.DoesNotContain(runner.Invocations, i => i.FileName == "docker" && i.Arguments.Contains("ssh://root@box"));
    }

    [Fact]
    public async Task The_new_login_is_remembered_even_when_the_build_then_fails()
    {
        // Host setup is irreversible from here: root SSH is now off, so `--host root@box` will never
        // work again. If the build fails (a broken Dockerfile — the likeliest first-deploy outcome) and
        // we hadn't persisted, `rask deploy` would say "no host" and `--host root@box` would be
        // refused by the box: locked out by a tool that forgot what it did.
        var fs = new FakeFileSystem();
        var console = new StringConsole { InputLines = ["y"] };
        var runner = new FakeProcessRunner
        {
            CaptureHandler = args =>
                IsHostProbe(args) ? new ProcessResult(0, BareHostProbe, string.Empty)
                : IsHostVerify(args) ? new ProcessResult(0, "rask-ok\n", string.Empty)
                : new ProcessResult(0, string.Empty, string.Empty),
            RunHandler = args => args.Contains("build") ? 1 : 0, // the Docker build fails
        };
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "root@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("\"host\": \"deploy@box\"", fs.ReadAllText("/proj/.rask/deploy.json"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bare_box_without_a_terminal_fails_before_docker_is_touched()
    {
        var console = new StringConsole(); // piped: nobody to confirm with
        var runner = new FakeProcessRunner
        {
            CaptureHandler = args => IsHostProbe(args) ? new ProcessResult(0, BareHostProbe, string.Empty) : new ProcessResult(0, string.Empty, string.Empty),
        };
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "root@box", "--app", "shop"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("--setup-host", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Invocations, i => i.FileName == "docker" && i.Arguments.Contains("build"));
    }

    [Fact]
    public async Task A_host_that_would_be_read_as_an_ssh_option_is_refused()
    {
        // ssh can't tell a destination from an option, so "-oProxyCommand=…" as a host runs that
        // command on THIS machine — and the host comes from the *committed* .rask/deploy.json, so a
        // hostile value could arrive by pull request and own anyone who deploys (or the CI runner).
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"-oProxyCommand=touch /tmp/pwned","name":"shop","port":9000}""");
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("would be read as an ssh option", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations); // nothing was launched at all
    }

    [Fact]
    public async Task A_domain_that_would_inject_caddy_directives_is_refused()
    {
        // The same threat model as the ssh host above, one field over: the domain is written verbatim
        // into the Caddyfile that fronts EVERY app on the box, and it too comes from the committed
        // .rask/deploy.json. A value that closes the site block reconfigures the whole host's proxy.
        var fs = new FakeFileSystem();
        fs.Seed(
            "/proj/.rask/deploy.json",
            """{"host":"deploy@box","name":"shop","domain":"app.example.com {\n}\n:80 {\n\trespond \"pwned\"\n}"}""");
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("isn't a valid domain", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations); // refused before anything was launched
    }

    [Fact]
    public async Task Container_port_flows_into_the_run_the_probe_and_the_proxy()
    {
        // The standalone wasm template used to be undeployable for exactly this reason: its nginx image
        // listened on a port nothing else knew about, so the proxy and the readiness probe both aimed at
        // a closed port. --container-port is the escape hatch for any Dockerfile that isn't on 8080.
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(
            ["--host", "deploy@box", "--app", "shop", "--domain", "shop.example.com", "--container-port", "3000"],
            CancellationToken.None);

        Assert.Equal(0, exit);

        // The app's own `run` — the shared Caddy proxy is started with `run --name` too.
        var run = runner.Invocations.Single(i => i.Arguments.Contains("rask.app=shop"));
        Assert.Contains("rask.port=3000", run.Arguments);

        var probe = runner.Invocations.Single(i => !i.Captured && i.Arguments.Contains(DeployCommand.CurlImage));
        Assert.Contains("http://localhost:3000/health", probe.Arguments);

        // ...and the proxy is pointed at the same port, not the default.
        Assert.Contains("shop-blue:3000", TheCaddyfile(fs));
    }

    [Fact]
    public async Task Container_port_is_remembered_only_when_it_is_not_the_default()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000", "--container-port", "3000"], CancellationToken.None);

        Assert.Contains("\"containerPort\": 3000", fs.Files[Path.GetFullPath("/proj/.rask/deploy.json")], StringComparison.Ordinal);

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000", "--container-port", "8080"], CancellationToken.None);

        Assert.DoesNotContain("containerPort", fs.Files[Path.GetFullPath("/proj/.rask/deploy.json")], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("70000")]
    [InlineData("http")]
    public async Task An_invalid_container_port_is_rejected(string value)
    {
        var console = new StringConsole();
        var runner = new FakeProcessRunner();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--container-port", value], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("--container-port must be a number", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_port_mode_container_is_labelled_so_the_host_inventory_can_see_it()
    {
        // Without labels a port-mode deploy is invisible to `docker ps --filter label=rask.managed`, so
        // moving the app to --domain later would leave the old container running and unaccounted for.
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(new FakeFileSystem(), runner, new StringConsole());

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        var run = runner.Invocations.Single(i => i.Arguments.Contains("rask.app=shop"));
        Assert.Contains("rask.managed=true", run.Arguments);
        Assert.Contains("rask.app=shop", run.Arguments);
        Assert.DoesNotContain("rask.domain=", run.Arguments); // ...but no domain, so it is never proxied
    }

    [Fact]
    public async Task An_env_file_parse_error_reports_the_line_number_not_the_line()
    {
        // The offending line lives in a file of secrets, and this message goes to stderr — and, in the
        // workflow --github-actions writes, into a CI log.
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.env.production", "GOOD=1\nAWS_SECRET_ACCESS_KEY-wJalrXUtnFEMI\n");
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--env-file", "/proj/.env.production"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("line 2", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain("wJalrXUtnFEMI", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void Dumped_logs_mask_the_values_we_passed_in()
    {
        // An app that echoes its configuration on a failed start is ordinary; the dump exists to show
        // why it failed, so short values stay readable and only real secrets are masked.
        var masked = DeployEnvironment.MaskSecrets(
            "starting with ConnectionStrings__App=Data Source=/data/app.db and key s3cr3t-value-here on port 8080",
            ["API_KEY=s3cr3t-value-here", "PORT=8080"]);

        Assert.DoesNotContain("s3cr3t-value-here", masked, StringComparison.Ordinal);
        Assert.Contains("port 8080", masked, StringComparison.Ordinal); // short value left alone
    }

    [Fact]
    public void Run_arguments_bound_the_logs_and_drop_privilege_escalation()
    {
        // A one-box deploy runs unattended for months: json-file logs are unbounded by default, and an
        // app filling the disk takes down every other app sharing the host with it.
        var args = DockerCommands.BuildRunArguments("deploy@box", "shop", domain: null, color: null, 9000, []);

        Assert.Contains("max-size=10m", args);
        Assert.Contains("max-file=3", args);
        Assert.Contains("no-new-privileges", args);
    }

    [Fact]
    public void Run_arguments_set_the_production_environment_unless_the_user_sets_their_own()
    {
        // Without this the deployed app runs in whatever environment the base image assumes — which is
        // what selects appsettings.Production.json and turns off the developer exception page.
        var args = DockerCommands.BuildRunArguments("deploy@box", "shop", domain: null, color: null, 9000, ["ASPNETCORE_ENVIRONMENT=Staging"]);

        // The default is left out rather than placed first: an inline -e beats --env-file, so ordering alone cannot
        // let the user win once their value travels in the env file.
        Assert.DoesNotContain("ASPNETCORE_ENVIRONMENT=Production", args, StringComparer.Ordinal);
        Assert.Contains("ASPNETCORE_ENVIRONMENT=Staging", args, StringComparer.Ordinal);
    }

    // ── Runtime environment: remembered by name, never by value ─────────────────────────────────────

    [Fact]
    public async Task Env_keys_are_remembered_but_values_never_are()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        await command.ExecuteAsync(
            ["--host", "deploy@box", "--app", "shop", "--port", "9000", "--env", "DB_PASSWORD=hunter2", "--env", "API_KEY=abc123"],
            CancellationToken.None);

        var config = fs.Files[Path.GetFullPath("/proj/.rask/deploy.json")];
        Assert.Contains("API_KEY", config, StringComparison.Ordinal);
        Assert.Contains("DB_PASSWORD", config, StringComparison.Ordinal);

        // The whole reason keys are stored rather than pairs: this file is committed.
        Assert.DoesNotContain("hunter2", config, StringComparison.Ordinal);
        Assert.DoesNotContain("abc123", config, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redeploy_missing_a_remembered_variable_refuses_rather_than_starting_without_it()
    {
        // The bug this prevents: a bare `rask deploy` — or the generated CI workflow, which passes no
        // --env at all — silently starting the app without its database password. It boots, answers its
        // health check, takes traffic, and is quietly misconfigured.
        var fs = new FakeFileSystem();
        fs.Seed(
            "/proj/.rask/deploy.json",
            """{"host":"deploy@box","name":"shop","port":9000,"envKeys":["API_KEY","DB_PASSWORD"]}""");
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("API_KEY", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("DB_PASSWORD", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("deploy.json", console.ErrorText, StringComparison.Ordinal); // ...and how to stop wanting it
        Assert.DoesNotContain(runner.Invocations, i => i.Arguments.Contains("build"));
    }

    [Fact]
    public async Task Supplying_the_remembered_variables_again_deploys_normally()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"shop","port":9000,"envKeys":["API_KEY"]}""");
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--env", "API_KEY=abc123"], CancellationToken.None);

        Assert.Equal(0, exit);
    }

    [Fact]
    public async Task An_env_file_satisfies_a_remembered_key_too()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.rask/deploy.json", """{"host":"deploy@box","name":"shop","port":9000,"envKeys":["API_KEY"]}""");
        fs.Seed("/proj/.env.production", "API_KEY=abc123\n");
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        var exit = await command.ExecuteAsync(["--env-file", "/proj/.env.production"], CancellationToken.None);

        Assert.Equal(0, exit);
    }

    [Fact]
    public async Task Runtime_values_go_through_an_env_file_not_the_command_line()
    {
        // -e KEY=VALUE puts the secret in this machine's process table, readable by any local user (and,
        // in the workflow --github-actions writes, on the CI runner). --env-file is read by the docker
        // CLI locally and sent over the API instead.
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var command = Create(fs, runner, new StringConsole());

        await command.ExecuteAsync(
            ["--host", "deploy@box", "--app", "shop", "--port", "9000", "--env", "DB_PASSWORD=hunter2"],
            CancellationToken.None);

        var run = runner.Invocations.Single(i => i.Arguments.Contains("rask.app=shop"));
        Assert.DoesNotContain("DB_PASSWORD=hunter2", run.Arguments);
        Assert.Contains("--env-file", run.Arguments);

        // ...and the file itself is deleted once the container has it.
        var envFile = run.Arguments[run.Arguments.ToList().IndexOf("--env-file") + 1];
        Assert.Contains("hunter2", fs.Written[Path.GetFullPath(envFile)], StringComparison.Ordinal);
        Assert.False(fs.FileExists(envFile), "the local env file must not outlive the run.");
    }

    [Fact]
    public void A_multiline_value_stays_inline_because_an_env_file_cannot_carry_it()
    {
        // A PEM key is the realistic case. Writing it to a line-oriented file would truncate it silently.
        Assert.False(DeployEnvironment.CanGoInEnvFile("KEY=-----BEGIN-----\nabc\n-----END-----"));
        Assert.True(DeployEnvironment.CanGoInEnvFile("KEY=simple"));

        var args = DockerCommands.BuildRunArguments(
            "deploy@box", "shop", domain: null, color: null, 9000,
            ["PEM=a\nb", "SIMPLE=1"], 8080, "current", "/tmp/x.env");

        Assert.Contains("PEM=a\nb", args);          // inline — the file can't hold it
        Assert.DoesNotContain("SIMPLE=1", args);   // in the file
    }

    [Theory]
    [InlineData(new[] { "A=1", "B=2" }, new[] { "A", "B" })]
    [InlineData(new[] { "B=2", "A=1" }, new[] { "A", "B" })]          // sorted, so the file is stable
    [InlineData(new[] { "A=1", "A=2" }, new[] { "A" })]               // de-duplicated
    [InlineData(new[] { "A=x=y" }, new[] { "A" })]                    // only the first '=' splits
    public void Env_keys_are_extracted_as_stable_sorted_names(string[] env, string[] expected) =>
        Assert.Equal(expected, DeployEnvironment.EnvKeysOf(env));

    /// <summary>Every proxy file the deploy wrote, run together — read from the write history, since each is deleted
    /// once it has been copied to the host.</summary>
    private static string TheCaddyfile(FakeFileSystem fs) => string.Join("\n", FakeProxy.WrittenFiles(fs));

    [Fact]
    public async Task The_live_url_names_the_machine_not_the_ssh_port()
    {
        // "http://box:2222:9000" is not a URL. The SSH port has nothing to do with the app's.
        var runner = new FakeProcessRunner { CaptureHandler = Captures() };
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box:2222", "--app", "shop", "--port", "9000"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("http://box:9000", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("box:2222:9000", console.OutText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new[] { "--setup-host", "--no-setup-host" }, "contradict")]
    [InlineData(new[] { "--no-deploy-user", "--deploy-user", "svc" }, "doesn't apply")]
    [InlineData(new[] { "--deploy-user", "root; rm -rf /" }, "isn't a valid Linux user name")]
    [InlineData(new[] { "--deploy-user", "1bad" }, "isn't a valid Linux user name")]
    public async Task Contradictory_or_unusable_setup_flags_are_rejected_before_we_connect(string[] flags, string expected)
    {
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), runner, console);

        var exit = await command.ExecuteAsync([.. new[] { "--host", "root@box", "--app", "shop" }, .. flags], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains(expected, console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations); // nothing reached the network
    }

    [Fact]
    public void Setup_flags_default_to_preparing_the_box_fully()
    {
        var parsed = Schema().Parse(["--host", "root@box"]);

        Assert.True(DeployCommand.TryResolveSetup(parsed, out var mode, out var options, out _));
        Assert.Equal(SetupMode.Ask, mode);
        Assert.Equal("deploy", options.DeployUser);
        Assert.True(options.Firewall);
        Assert.True(options.HardenSsh);
    }

    [Fact]
    public void Each_setup_step_can_be_opted_out_of_individually()
    {
        var parsed = Schema().Parse(["--no-deploy-user", "--no-firewall", "--no-harden-ssh", "--setup-host"]);

        Assert.True(DeployCommand.TryResolveSetup(parsed, out var mode, out var options, out _));
        Assert.Equal(SetupMode.Forced, mode);
        Assert.Null(options.DeployUser);
        Assert.False(options.Firewall);
        Assert.False(options.HardenSsh);
    }

    // ── GitHub Actions ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Github_actions_writes_a_workflow_and_names_the_secrets_to_set()
    {
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner();
        var console = new StringConsole();
        var command = Create(fs, runner, console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box.example.com", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(runner.Invocations); // pure scaffolding — works offline, before the box exists
        var workflow = fs.ReadAllText("/proj/.github/workflows/deploy.yml");
        Assert.Contains("rask deploy --no-setup-host", workflow, StringComparison.Ordinal);
        Assert.Contains("cancel-in-progress: false", workflow, StringComparison.Ordinal);
        Assert.Contains("gh secret set RASK_SSH_PRIVATE_KEY", console.OutText, StringComparison.Ordinal);

        // A named runner image and the CLI that wrote the file: neither moves under the job unreviewed.
        Assert.DoesNotContain("runs-on: ubuntu-latest", workflow, StringComparison.Ordinal);
        Assert.Contains("runs-on: ubuntu-26.04", workflow, StringComparison.Ordinal);
        Assert.Contains($"dotnet tool update --global Rask.Cli --allow-downgrade --version {CliMetadata.Version}", workflow, StringComparison.Ordinal);
        Assert.Contains("ssh-keyscan box.example.com", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_writes_the_config_the_workflow_will_read()
    {
        // The workflow resolves host/domain from .rask/deploy.json. Generating a workflow before the
        // first successful deploy — the obvious order to work in — would otherwise emit a job that
        // fails on its first run with "No host to deploy to".
        var fs = new FakeFileSystem();
        var command = Create(fs, new FakeProcessRunner(), new StringConsole());

        var exit = await command.ExecuteAsync(
            ["--host", "deploy@box.example.com", "--domain", "shop.example.com", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Equal(0, exit);
        var config = fs.ReadAllText("/proj/.rask/deploy.json");
        Assert.Contains("\"host\": \"deploy@box.example.com\"", config, StringComparison.Ordinal);
        Assert.Contains("\"domain\": \"shop.example.com\"", config, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_dry_run_writes_no_config_either()
    {
        var fs = new FakeFileSystem();
        var command = Create(fs, new FakeProcessRunner(), new StringConsole());

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions", "--dry-run"], CancellationToken.None);

        Assert.False(fs.FileExists("/proj/.rask/deploy.json"));
    }

    [Fact]
    public async Task The_keyscan_hint_passes_a_custom_ssh_port_as_a_flag_not_part_of_the_host()
    {
        // `ssh-keyscan box:2222` scans nothing, so RASK_SSH_KNOWN_HOSTS would be set to an empty
        // string and every CI deploy would fail host-key verification.
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), new FakeProcessRunner(), console);

        await command.ExecuteAsync(["--host", "deploy@box.example.com:2222", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Contains("ssh-keyscan -p 2222 box.example.com", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("box.example.com:2222 2>", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_never_provisions_the_host_from_ci()
    {
        // A box that isn't ready must fail the job, not be silently reconfigured from a runner.
        var fs = new FakeFileSystem();
        var command = Create(fs, new FakeProcessRunner(), new StringConsole());

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions"], CancellationToken.None);

        // Every line the runner actually executes must opt out of host setup. Comments may still
        // mention `rask deploy --setup-host` — that's the instruction to run it from your own machine.
        var executable = fs.ReadAllText("/proj/.github/workflows/deploy.yml")
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => !l.StartsWith('#') && l.Contains("rask deploy", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(executable);
        Assert.All(executable, line => Assert.Contains("--no-setup-host", line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Github_actions_dry_run_prints_the_workflow_without_writing_it()
    {
        var fs = new FakeFileSystem();
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions", "--dry-run"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.False(fs.FileExists("/proj/.github/workflows/deploy.yml"));
        Assert.Contains("name: Deploy", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_deploys_once_the_ci_workflow_has_passed_on_main()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.github/workflows/ci.yml", "name: CI\non:\n  push:\n    branches: [main]\n  pull_request:\n");
        fs.Seed("/proj/.github/workflows/docs.yml", "name: Docs\non:\n  push:\n");
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Equal(0, exit);
        var workflow = fs.ReadAllText("/proj/.github/workflows/deploy.yml");
        Assert.Contains("  workflow_run:\n    workflows: ['CI']\n    types: [completed]\n    branches: [main]\n  workflow_dispatch:\n", workflow, StringComparison.Ordinal);
        Assert.DoesNotContain("\n  push:", workflow, StringComparison.Ordinal);
        Assert.Contains("github.event.workflow_run.conclusion == 'success' && github.event.workflow_run.event == 'push'", workflow, StringComparison.Ordinal);
        Assert.Contains("ref: ${{ github.event.workflow_run.head_sha || github.sha }}", workflow, StringComparison.Ordinal);
        Assert.Contains("group: rask-deploy-${{ github.ref }}", workflow, StringComparison.Ordinal);
        Assert.Contains("'CI' workflow has passed", console.OutText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("build.yml", "name: \"Build & test\"\non: [push, pull_request]\n", "Build & test")]
    [InlineData("checks.yaml", "on:\n  push:\n", ".github/workflows/checks.yaml")]
    [InlineData("it's.yml", "name: It's CI\non: push\n", "It''s CI")]
    public async Task Github_actions_waits_on_the_only_workflow_that_runs_on_push(string file, string content, string named)
    {
        var fs = new FakeFileSystem();
        fs.Seed($"/proj/.github/workflows/{file}", content);
        fs.Seed("/proj/.github/workflows/release.yml", "name: Release\non:\n  workflow_dispatch:\n");
        var command = Create(fs, new FakeProcessRunner(), new StringConsole());

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Contains($"workflows: ['{named}']", fs.ReadAllText("/proj/.github/workflows/deploy.yml"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_without_a_ci_workflow_deploys_every_push_and_says_how_to_wait_for_ci()
    {
        var fs = new FakeFileSystem();
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions"], CancellationToken.None);

        var workflow = fs.ReadAllText("/proj/.github/workflows/deploy.yml");
        Assert.Contains("  push:\n    branches: [main]\n  workflow_dispatch:\n", workflow, StringComparison.Ordinal);
        Assert.Contains("# No CI workflow was found", workflow, StringComparison.Ordinal);
        Assert.Contains("#   workflow_run:", workflow, StringComparison.Ordinal);
        Assert.Contains("It deploys every push to main", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_prints_a_deploy_only_key_for_the_repository()
    {
        var console = new StringConsole();
        var command = Create(new FakeFileSystem(), new FakeProcessRunner(), console);

        await command.ExecuteAsync(["--host", "deploy@box.example.com:2222", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Contains("ssh-keygen -t ed25519 -N '' -C rask-deploy-shop -f ~/.ssh/rask-deploy-shop", console.OutText, StringComparison.Ordinal);
        Assert.Contains("ssh -p 2222 deploy@box.example.com \"echo 'restrict,port-forwarding $(cat ~/.ssh/rask-deploy-shop.pub)' >> ~/.ssh/authorized_keys\"", console.OutText, StringComparison.Ordinal);
        Assert.Contains("gh secret set RASK_SSH_PRIVATE_KEY < ~/.ssh/rask-deploy-shop", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("id_ed25519", console.OutText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.24.0", "0.25.1", "0.25.1")]   // an upgraded CLI moves the pin up
    [InlineData("0.25.1", "0.25.1", null)]       // already there
    [InlineData("0.26.0", "0.25.1", null)]       // a teammate on an older CLI never moves it down
    [InlineData("0.24.0", "0.0.0", null)]        // a development build moves nothing
    public void A_generated_workflow_s_pin_moves_up_to_the_cli_and_nowhere_else(string pinned, string cli, string? expected)
    {
        var workflow = GitHubActionsWorkflow.Render(ciWorkflow: null, pinned) + "# my own line\n";

        var repinned = GitHubActionsWorkflow.Repin(workflow, cli);

        if (expected is null)
        {
            Assert.Null(repinned);
            return;
        }

        Assert.NotNull(repinned);
        Assert.Equal(pinned, repinned.Value.Pinned);
        Assert.Equal(workflow.Replace($"--allow-downgrade --version {pinned}", $"--allow-downgrade --version {expected}", StringComparison.Ordinal), repinned.Value.Updated);
    }

    [Fact]
    public void A_workflow_installs_its_pinned_cli_whatever_the_runner_already_holds()
    {
        var workflow = GitHubActionsWorkflow.Render(ciWorkflow: "CI", "0.25.1");

        Assert.Contains("run: dotnet tool update --global Rask.Cli --allow-downgrade --version 0.25.1", workflow, StringComparison.Ordinal);
        Assert.DoesNotContain("dotnet tool install", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void An_older_generated_workflow_s_install_line_moves_to_the_downgrading_update()
    {
        var older = GitHubActionsWorkflow.Render(ciWorkflow: null, "0.24.0")
            .Replace("dotnet tool update --global Rask.Cli --allow-downgrade --version", "dotnet tool install --global Rask.Cli --version", StringComparison.Ordinal);

        var repinned = GitHubActionsWorkflow.Repin(older, "0.25.1");

        Assert.NotNull(repinned);
        Assert.Contains("run: dotnet tool update --global Rask.Cli --allow-downgrade --version 0.25.1\n", repinned.Value.Updated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_manual_run_of_the_workflow_can_roll_back_with_the_deploy_s_own_flags()
    {
        var workflow = GitHubActionsWorkflow.Render(ciWorkflow: "CI", "0.25.1");

        Assert.Contains("  workflow_dispatch:\n    inputs:\n      action:\n", workflow, StringComparison.Ordinal);
        Assert.Contains("options: [deploy, rollback]", workflow, StringComparison.Ordinal);
        Assert.Contains("RASK_ACTION: ${{ github.event_name == 'workflow_dispatch' && inputs.action == 'rollback' && 'rollback' || '' }}", workflow, StringComparison.Ordinal);
        Assert.Contains("run: rask deploy $RASK_ACTION --no-setup-host", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void A_workflow_a_person_wrote_is_never_repinned() =>
        Assert.Null(GitHubActionsWorkflow.Repin("# mine\n  run: dotnet tool install --global Rask.Cli --version 0.1.0\n", "9.9.9"));

    [Fact]
    public async Task A_deploy_after_a_cli_upgrade_moves_the_workflow_s_pin_and_says_so()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.github/workflows/deploy.yml", GitHubActionsWorkflow.Render(ciWorkflow: null, "0.24.0"));
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner { CaptureHandler = Captures() }, console);
        command.CliVersion = "0.25.1";

        await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000"], CancellationToken.None);

        var workflow = fs.ReadAllText("/proj/.github/workflows/deploy.yml");
        Assert.Contains("dotnet tool update --global Rask.Cli --allow-downgrade --version 0.25.1", workflow, StringComparison.Ordinal);
        Assert.Contains("from 0.24.0 to 0.25.1", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dry_run_says_it_would_move_the_pin_and_leaves_the_file_alone()
    {
        var fs = new FakeFileSystem();
        var before = GitHubActionsWorkflow.Render(ciWorkflow: null, "0.24.0");
        fs.Seed("/proj/.github/workflows/deploy.yml", before);
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);
        command.CliVersion = "0.25.1";

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--port", "9000", "--dry-run"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(before, fs.ReadAllText("/proj/.github/workflows/deploy.yml"));
        Assert.Contains("Would move", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_on_its_own_workflow_moves_the_pin_instead_of_refusing()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.github/workflows/deploy.yml", GitHubActionsWorkflow.Render(ciWorkflow: null, "0.24.0"));
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);
        command.CliVersion = "0.25.1";

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("--version 0.25.1", fs.ReadAllText("/proj/.github/workflows/deploy.yml"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Github_actions_wont_overwrite_a_workflow_youve_edited()
    {
        var fs = new FakeFileSystem();
        fs.Seed("/proj/.github/workflows/deploy.yml", "# mine, hand-tuned");
        var console = new StringConsole();
        var command = Create(fs, new FakeProcessRunner(), console);

        var exit = await command.ExecuteAsync(["--host", "deploy@box", "--app", "shop", "--github-actions"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Equal("# mine, hand-tuned", fs.ReadAllText("/proj/.github/workflows/deploy.yml"));
        Assert.Contains("already exists", console.ErrorText, StringComparison.Ordinal);
    }
}

public sealed class ArgumentSchemaMultiOptionTests
{
    [Fact]
    public void A_repeatable_option_collects_every_repeat_in_order()
    {
        var parsed = new ArgumentSchema().MultiOption("env", 'e')
            .Parse(["--env", "A=1", "-e", "B=2", "--env=C=3"]);

        Assert.False(parsed.HasErrors);
        Assert.Equal(["A=1", "B=2", "C=3"], parsed.MultiOption("env"));
    }

    [Fact]
    public void A_repeatable_option_is_empty_when_absent()
    {
        var parsed = new ArgumentSchema().MultiOption("env").Parse([]);

        Assert.Empty(parsed.MultiOption("env"));
    }
}
