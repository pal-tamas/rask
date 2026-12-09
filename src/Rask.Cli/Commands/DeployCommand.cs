using Rask.Cli.Scaffolding;
using static Rask.Cli.Commands.DeployEnvironment;
using static Rask.Cli.Commands.DockerCommands;
using static Rask.Cli.Commands.ProxyCommands;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask deploy</c> — build the app's Docker image here (for the host's platform), stream it to a single host
/// over SSH and run it there, and (when a <c>--domain</c> is given) front it with a shared Caddy reverse proxy that
/// fetches an automatic Let's Encrypt certificate. Every operation on the box is <c>docker -H ssh://user@host …</c>,
/// so there's no registry: the image goes over as <c>docker save | gzip | docker -H ssh://host load</c>
/// (see <c>DeployCommand.Ship.cs</c>). A machine with no Linux Docker engine builds on the box instead.
///
/// <para>Host setup is the one exception, and it has to be: installing Docker over
/// <c>docker -H ssh://</c> is chicken-and-egg, so <see cref="HostSetup"/> shells out to plain
/// <c>ssh</c>. Handed a bare box, <c>rask deploy</c> installs Docker, creates a non-root deploy login,
/// configures a firewall and hardens SSH — so a fresh VPS reaches a live HTTPS app without the user
/// ever opening an SSH session themselves.</para>
///
/// <para>Multiple apps coexist on one box: each app container carries <c>rask.*</c> labels, so the box is
/// self-describing, and the shared proxy keeps one config file per app, so a deploy writes only its own. The
/// domain path is blue-green: the new container starts alongside the old and is waited on until its container
/// is <c>Running</c> and answers an HTTP health check; then, under the box's deploy lock, Caddy is reloaded to
/// point at it, the route is checked through the proxy, and only then is the old container removed — so a
/// container that fails to start, fails its probe, or isn't reached through the proxy never keeps traffic
/// (the previous version keeps serving). The swap gates on <c>--health-path</c>
/// (default <c>/health</c>, the endpoint <c>rask new</c> scaffolds); <c>--no-health-check</c> falls back to
/// the container-running gate only.</para>
/// </summary>
internal sealed partial class DeployCommand : CliCommand
{
    /// <summary>
    /// The port an app listens on <em>inside</em> its container, unless <c>--container-port</c> says otherwise.
    /// Every Dockerfile <c>rask new --docker</c> emits listens here, so the default is right for scaffolded
    /// apps; a hand-written Dockerfile that exposes something else needs the flag (it is then remembered).
    /// </summary>
    internal const int DefaultContainerPort = 8080;

    /// <summary>The shared docker network app containers and the Caddy proxy join in domain mode.</summary>
    internal const string Network = "rask";

    /// <summary>The shared reverse-proxy container name (one per host, routes every app's domain).</summary>
    internal const string CaddyContainer = "rask-caddy";

    /// <summary>The stock proxy image (a box with a DNS provider runs one built from it).</summary>
    internal const string CaddyImage = "caddy:2";

    /// <summary>A tiny, pinned curl image run as an ephemeral readiness probe joined to the target's netns.</summary>
    internal const string CurlImage = "curlimages/curl:8.24.0";

    /// <summary>The default path the HTTP readiness probe hits — the endpoint <c>rask new</c> scaffolds.</summary>
    internal const string DefaultHealthPath = "/health";

    /// <summary>
    /// The tag the running app is built to, and the one holding the version it replaced.
    ///
    /// <para>Deploys used to build straight to <c>:latest</c> every time, which left the previous image
    /// untagged and therefore unrecoverable — so a bad deploy that <em>passed</em> its health check (it
    /// starts and answers, it's just wrong) could only be undone by building again from fixed source.
    /// Keeping the last image under its own tag is what makes <c>rask deploy rollback</c> possible at
    /// all.</para>
    /// </summary>
    internal const string CurrentTag = "current";

    internal const string PreviousTag = "previous";

    private readonly IFileSystem _fileSystem;
    private readonly IProcessRunner _direct;
    private readonly TunnelRunner _tunnel;
    private readonly DeadlineRunner _process;
    private readonly string _workingDirectory;

    public DeployCommand(IConsole console, IFileSystem fileSystem, IProcessRunner process, string workingDirectory)
        : base(console)
    {
        _fileSystem = fileSystem;
        _direct = process;
        // When a deploy holds one SSH connection to the box, every docker call goes over it (DockerTunnel).
        _tunnel = new TunnelRunner(process);
        // Every docker call a deploy makes is held to a deadline (DeployDeadlines), so a stalled one fails named.
        _process = new DeadlineRunner(_tunnel);
        _workingDirectory = workingDirectory;
    }

    /// <summary>
    /// The pause between two readiness asks — a container running, an app answering, a reload, a route. The first ask
    /// goes out at once; this is only the gap before the next. Zero in tests.
    /// </summary>
    internal TimeSpan ReadinessDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>An upper bound on readiness asks besides <see cref="ReadinessTimeout"/> — one in tests.</summary>
    internal int ReadinessAttempts { get; set; } = int.MaxValue;

    /// <summary>How long a readiness wait keeps asking before the deploy gives the new version up.</summary>
    internal TimeSpan ReadinessTimeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>How a readiness pause is spent — replaced in tests, so a test can count the pauses instead of sleeping them.</summary>
    internal Func<TimeSpan, CancellationToken, Task> ReadinessSleep { get; set; } = Task.Delay;

    /// <summary>
    /// Whether every docker step of a deploy or rollback goes over one SSH connection (<see cref="DockerTunnel"/>) instead
    /// of each opening its own. On for the real CLI; off for tests, whose fake runner has no ssh to hold open.
    /// </summary>
    internal bool ShareSshConnection { get; set; }

    /// <summary>How long opening that connection may take before the deploy goes on without it.</summary>
    internal TimeSpan TunnelTimeout { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Makes the owner-only directory the forwarded socket lives in — a fixed one in tests.</summary>
    internal Func<string> CreateTunnelDirectory { get; set; } = DockerTunnel.CreateTempDirectory;

    private ReadinessPoll Readiness => new()
    {
        Interval = ReadinessDelay,
        Timeout = ReadinessTimeout,
        MaxAttempts = ReadinessAttempts,
        Clock = Clock,
        Sleep = ReadinessSleep,
    };

    /// <summary>How long to wait after the proxy has been pointed at the new color before stopping the old
    /// one — see <see cref="ShutdownBudget.PreStopDrainSeconds"/>. Overridden to zero in tests.</summary>
    internal TimeSpan PreStopDrainDelay { get; set; } = TimeSpan.FromSeconds(ShutdownBudget.PreStopDrainSeconds);

    /// <summary>The app's <c>"stopTimeout"</c> as <c>.rask/deploy.json</c> says it (default 30m) — what a deploy remembers.</summary>
    internal TimeSpan StopTimeoutSetting { get; set; } = ShutdownBudget.DefaultStopTimeout;

    /// <summary>
    /// How long the retiring container may take to finish its running jobs before it is killed — the app's
    /// <c>"stopTimeout"</c>, raised to its <c>"waitForWork"</c> when that is longer (<see cref="ShutdownBudget.For"/>):
    /// the top rung of <see cref="ShutdownBudget"/>, so the app's own <c>HostOptions.ShutdownTimeout</c> follows it too.
    /// </summary>
    internal TimeSpan StopBudget => ShutdownBudget.For(StopTimeoutSetting, WorkWait);

    /// <summary>How long each step may take — the build's two from <c>.rask/deploy.json</c>. Shortened in tests.</summary>
    internal DeployDeadlines Deadlines
    {
        get => _process.Deadlines;
        set => _process.Deadlines = value;
    }

    /// <summary>The deeper readiness path a new version must answer after its health path — <c>--ready-path</c>, or none.</summary>
    internal string? ReadyPath { get; set; }

    /// <summary>The host directories mounted into the app's containers (<c>"volumes"</c> in <c>.rask/deploy.json</c>).</summary>
    internal IReadOnlyList<string> Volumes { get; set; } = [];

    public override string Name => "deploy";

    public override string Summary => "Build the app here and deploy it to a single host over SSH (auto-HTTPS with --domain).";

    public override IReadOnlyList<(string Name, string Description)> Arguments =>
    [
        ("[<action>]", "Operate on what's already deployed instead of deploying (omit to deploy)."),
    ];

    // The shape only — the actions and options are each listed once below, and --help renders both.
    public override string Usage => "rask deploy [<action>] [options]";

    public override IReadOnlyList<string> Examples =>
    [
        "rask deploy --host root@box.example.com --domain app.example.com",
        "rask deploy --domain example.com --domain www.example.com",
        "rask deploy --host deploy@box.example.com --port 8080",
        "rask deploy --env Rask:Mail:Smtp:Password=... --env-file .env.production",
        "rask deploy --github-actions",
        "rask deploy --dry-run",
        "rask deploy status",
        "rask deploy logs --follow",
        "rask deploy rollback",
        "rask deploy rollback --accept-rewritten-data",
    ];

    /// <summary>Options that only matter the first time a box is deployed to — grouped so --help stays readable.</summary>
    private const string SetupGroup = "Host setup options (first deploy to a box)";

    public override ArgumentSchema? OptionSchema => CreateSchema();

    private static ArgumentSchema CreateSchema() =>
        new ArgumentSchema()
            .Verb("status", "Show what is running on the host, and what a rollback would restore.")
            .Verb("logs", "Print the deployed app's logs.")
            .Verb("rollback", "Put the previous image back.")
            // No short name: '-h' is reserved for --help across the whole CLI, and a command that claimed
            // it would silently print help instead of running (see CliApplication.RequestsHelp).
            .Option("host", null, "user@host", "SSH target to build and run on (remembered in .rask/deploy.json).")
            .MultiOption("domain", 'd', "host", "Public domain to serve over HTTPS via Caddy (implies ports 80/443; repeatable or comma-separated, the first is the primary).")
            .MultiOption("redirect", null, "host", "Host the proxy redirects (308) to the primary domain, path kept; '*.example.com' for every subdomain (repeatable; remembered).")
            .Option("dns", valueHint: "provider", description: "Prove certificates over DNS (needed for a '*.' host): 'azure'. Kept by the proxy once set.")
            .Option("dns-env-file", valueHint: "path", description: "The DNS provider's credentials (KEY=VALUE lines), read when the proxy is (re)created; never stored.")
            .Option("port", valueHint: "n", description: "Published port when not using --domain (default: 8080).")
            .Option("container-port", valueHint: "n", description: "Port the app listens on inside the container (default: 8080; remembered).")
            .Option("project", 'p', "path", "Project to deploy (default: found from the current directory).")
            .Option("app", null, "name", "Container/app name (default: derived from the project).")
            .Option("dockerfile", valueHint: "path", description: "Dockerfile to build (default: ./Dockerfile).")
            .Option("env-file", valueHint: "path", description: "File of KEY=VALUE lines to pass to the container.")
            .MultiOption("env", 'e', "KEY=VALUE", "Environment variable to pass (repeatable).")
            .Option("health-path", valueHint: "path", description: "HTTP path probed for readiness before traffic moves to the new version (default: /health).")
            .Flag("no-health-check", description: "Skip the post-deploy HTTP health check.")
            .Option("ready-path", valueHint: "path", description: "A deeper readiness path probed after the health path before traffic moves, e.g. /health/ready opening the database (remembered).")
            .Option("wait-for-work", valueHint: "minutes", description: "How long to wait for the running version's uninterruptible jobs to end before stopping it (default: 30; '1h' works too; remembered).")
            .Flag("accept-rewritten-data", description: "Roll back even though the serving version's deploy ran a migration that rewrote the rows (rollback only; restore the backup taken before it first).")
            .Flag("force", description: "Deploy even while uninterruptible jobs run, cutting them, instead of waiting for them.")
            .Flag("no-prune", description: "Skip this deploy's clean-up of old images and build cache (`rask host clean` runs it on demand).")
            .Flag("github-actions", description: "Write a .github/workflows/deploy.yml that runs this deploy once CI passes on main, and print how to set its deploy-only key.")
            .Flag("dry-run", description: "Print the docker commands that would run without changing anything.")
            .WithJson()
            .Option("tail", valueHint: "n", description: "Log lines to show (logs only; default: 100, 'all' for everything).")
            // '-f' was --fields CLI-wide while `rask generate` existed, so this went without a short and
            // paid the `docker logs -f` muscle-memory cost. That command is gone and the letter is free,
            // so the tail of a log reads the way every other tool spells it. CliApplicationTests keeps
            // one meaning per short, which is what makes reclaiming a freed letter safe.
            .Flag("follow", 'f', description: "Stream new log lines until interrupted (logs only).")
            .Flag("setup-host", group: SetupGroup, description: "Prepare the host without asking (installs Docker, creates the deploy user, firewall, SSH hardening).")
            .Flag("no-setup-host", group: SetupGroup, description: "Never change the host; fail with instructions if it isn't ready.")
            .Option("deploy-user", valueHint: "name", group: SetupGroup, description: "Non-root login to create and deploy as when given a root host (default: deploy).")
            .Flag("no-deploy-user", group: SetupGroup, description: "Keep deploying as the --host login instead of creating a non-root one.")
            .Flag("no-firewall", group: SetupGroup, description: "Don't configure ufw on the host.")
            .Flag("no-harden-ssh", group: SetupGroup, description: "Don't disable SSH password login and root login on the host.");

    public override async Task<int> ExecuteAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var schema = CreateSchema();

        var parsed = schema.Parse(args);
        if (parsed.HasErrors)
        {
            return Fail(parsed.Errors);
        }

        // A bare `rask deploy` deploys; a verb after it operates on what is already deployed.
        if (parsed.Positionals.Count > 0 && !schema.TryResolveVerb(parsed.Positionals[0], out _))
        {
            return FailUnknownVerb(parsed.Positionals[0], schema);
        }

        if (parsed.Positionals.Count > 1)
        {
            return Fail($"Unexpected argument '{parsed.Positionals[1]}'.");
        }

        var action = parsed.Positionals.Count > 0 ? parsed.Positionals[0] : null;
        if (!TryRejectMisplacedOptions(parsed, action, out var optionError))
        {
            return Fail(optionError!);
        }

        // Flags win over the persisted config; anything unset falls back to .rask/deploy.json.
        var config = DeployConfig.Load(_fileSystem, _workingDirectory, Console);
        var plan = new DeployPlan
        {
            Parsed = parsed,
            Config = config,
            Action = action,
            EnvFile = parsed.Option("env-file") ?? config.EnvFile,
            DryRun = parsed.HasFlag("dry-run"),
            Prunes = !parsed.HasFlag("no-prune"),
        };

        var failure = ResolvePorts(plan)
            ?? ResolveEndpoint(plan)
            ?? await ResolveProjectAsync(plan).ConfigureAwait(false)
            ?? await ResolveEnvAsync(plan).ConfigureAwait(false)
            ?? ResolveHealthAndSetup(plan)
            ?? ResolveAppSettings(plan);
        if (failure is not null)
        {
            return failure.Value;
        }

        try
        {
            return await RunPlanAsync(plan, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException stalled)
        {
            Console.WriteErrorLine($"{stalled.Message} on {plan.Host} — stopped the deploy there.", ConsoleStyle.Error);
            await Console.Error.WriteLineAsync("Traffic moves to a new version only once it has passed its checks, so unless the switch above finished, the previous version keeps serving. See what runs: rask deploy status", cancellationToken).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>Everything a deploy resolved from its flags and <c>.rask/deploy.json</c>, before touching the host.</summary>
    private sealed class DeployPlan
    {
        public required ParsedArguments Parsed { get; init; }

        public required DeployConfig Config { get; init; }

        public string? Action { get; init; }

        public string? EnvFile { get; init; }

        public bool DryRun { get; init; }

        /// <summary>Whether a deploy that serves cleans up after itself — <c>false</c> under <c>--no-prune</c>.</summary>
        public bool Prunes { get; init; } = true;

        public string Host { get; set; } = string.Empty;

        public SshTarget SshTarget { get; set; }

        public string? Domain { get; set; }

        /// <summary>The hosts redirected to the primary domain, as a site string; empty when none.</summary>
        public string Redirects { get; set; } = string.Empty;

        /// <summary>The DNS provider asked for with <c>--dns</c>, or <c>null</c> — the running proxy may already have one.</summary>
        public DnsProvider? Dns { get; set; }

        /// <summary>The provider's credentials file (<c>--dns-env-file</c>), checked to exist and to set every variable.</summary>
        public string? DnsEnvFile { get; set; }

        public int Port { get; set; }

        public int ContainerPort { get; set; }

        public string? ProjectSetting { get; set; }

        public string Dockerfile { get; set; } = string.Empty;

        public string ContextDir { get; set; } = string.Empty;

        public string Slug { get; set; } = string.Empty;

        public IReadOnlyList<string> Env { get; set; } = [];

        public bool HealthEnabled { get; set; }

        public string HealthPath { get; set; } = string.Empty;

        public SetupMode SetupMode { get; set; }

        public BootstrapOptions? BootstrapOptions { get; set; }

        /// <summary>The port to remember: none in domain mode, where no host port is published.</summary>
        public int? PublishedPort => Domain is null ? Port : null;
    }

    private void PersistConfig(string host, string? domain, int? port, string slug, string? project, string? envFile, bool healthEnabled, string healthPath, int containerPort, IReadOnlyList<string>? env = null, string? redirects = null)
    {
        var config = new DeployConfig
        {
            Host = host,
            Port = port,
            Name = slug,
            Project = project,
            EnvFile = envFile,
            // Only persist non-defaults so a fresh deploy.json stays clean (default path, health on).
            HealthPath = string.Equals(healthPath, DefaultHealthPath, StringComparison.Ordinal) ? null : healthPath,
            HealthCheckDisabled = healthEnabled ? null : true,
            ContainerPort = containerPort == DefaultContainerPort ? null : containerPort,
            // Keys only — this file is committed. See DeployConfig.EnvKeys.
            // The release name is not one of them: each deploy names its own, so none needs to repeat it.
            EnvKeys = EnvKeysOf(env ?? []).Where(k => !string.Equals(k, ReleaseName.Key, StringComparison.Ordinal)).ToArray() is { Length: > 0 } keys ? keys : null,
            // Always written, default included: this is the knob an app with long jobs turns, so it is in plain sight.
            StopTimeout = Cli.StopTimeout.Format(StopTimeoutSetting),
            // Written only when turned: the defaults suit a build that prints as it goes.
            BuildTimeout = Deadlines.Build == DeployDeadlines.DefaultBuild ? null : Cli.StopTimeout.Format(Deadlines.Build),
            BuildIdleTimeout = Deadlines.BuildIdle == DeployDeadlines.DefaultBuildIdle ? null : Cli.StopTimeout.Format(Deadlines.BuildIdle),
            MigrateTimeout = Deadlines.Migrate == DeployDeadlines.DefaultMigrate ? null : Cli.StopTimeout.Format(Deadlines.Migrate),
            ReadyPath = ReadyPath,
            Volumes = Volumes.Count == 0 ? null : [.. Volumes],
            WaitForWork = WorkWait == DefaultWorkWait ? null : Cli.StopTimeout.Format(WorkWait),
        };

        // The disk settings are the app's own words, kept as written: a deploy never adds them.
        DiskPolicy.Remember(config);

        // One domain stays "domain", as an older Rask wrote it; several become "domains".
        config.SetSite(domain);
        // The DNS provider is NOT remembered: the running proxy carries it (its rask.dns label), and its credentials
        // must never reach this committed file.
        config.SetRedirects(redirects);
        config.Save(_fileSystem, _workingDirectory);
    }

    private void PrintPlan(string host, string slug, string? domain, int port, int containerPort, string dockerfile, string contextDir, IReadOnlyList<string> env, bool healthEnabled, string healthPath, string redirects = "", DnsProvider? dns = null, bool prunes = true)
    {
        var writer = Console.Out;
        writer.WriteLine("Dry run — the following docker commands would run (no changes made):");
        writer.WriteLine();
        void Line(IReadOnlyList<string> args) => writer.WriteLine($"  docker {string.Join(' ', args)}");

        // Never echo secret values (e.g. from --env-file) to stdout — show the keys, hide the values.
        var redacted = RedactEnv(env);

        writer.WriteLine($"  # take {slug}'s own deploy lock for the whole deploy (renewed while held, so another deploy of {slug} waits):");
        Line(BuildAppLockArguments(host, slug, slug));
        writer.WriteLine($"  # check over ssh that the box has room to build (stops below {DiskSpace.Format(DiskPolicy.MinFree)} free, warns below {DiskPolicy.DescribeWarn()})");
        var release = PrintBuildPlan(writer, host, slug, dockerfile, contextDir, env);
        writer.WriteLine($"  # before the running version is stopped or switched, ask it for uninterruptible jobs, waiting up to {Cli.StopTimeout.Format(WorkWait)} while any runs{(ForceOverWork ? " (--force: cut them instead)" : "")}:");
        Line(BuildImageOfArguments(host, domain is null ? slug : $"{slug}-<running colour>"));
        Line(BuildJobsBusyArguments(host, slug, domain, redacted, "<its image>"));
        PrintMigrationPlan(writer, host, slug, domain, redacted);
        if (domain is null)
        {
            Line(BuildStopArguments(host, slug, ShutdownBudget.PortModeStopTimeout));
            writer.WriteLine("  # kept, stopped, until the new container is healthy — started again if it is not:");
            Line(BuildRenameArguments(host, slug, HeldContainer(slug)));
            Line(BuildRunArguments(host, slug, domain: null, color: null, port, redacted, containerPort, stopTimeout: ShutdownBudget.PortModeStopTimeout, release: release, volumes: Volumes));
            PrintGatePlan(writer, host, slug, containerPort, healthEnabled, healthPath);

            writer.WriteLine("  # once it serves, the kept version goes; if it does not, it is kept as -failed (its log saved) and the kept one started again:");
            Line(BuildRemoveArguments(host, HeldContainer(slug)));
        }
        else
        {
            const string color = "blue"; // representative: the first color on a fresh host
            var container = $"{slug}-{color}";
            Line(BuildListArguments(host));
            writer.WriteLine("  # when the box has no network yet, under the deploy lock:");
            Line(BuildNetworkCreateArguments(host, Network));
            Line(BuildRunArguments(host, slug, domain, color, containerPort, redacted, containerPort, redirects: redirects, stopTimeout: StopBudget, release: release, volumes: Volumes));
            PrintGatePlan(writer, host, container, containerPort, healthEnabled, healthPath);

            PrintSwitchPlan(writer, host, slug, domain, container, healthEnabled ? healthPath : "/", dns);
        }

        if (!prunes)
        {
            writer.WriteLine($"  # --no-prune: no clean-up after this deploy (`rask host clean --host {host}` runs it when you choose); release {slug}'s own lock");
            return;
        }

        writer.WriteLine("  # once it serves, under the box's lock: remove untagged images (image prune, never -a: :previous is the rollback), then trim the build cache (builder prune -a: shared records too, and it removes no image)");
        Line(BuildLockArguments(host, slug));
        Line(PruneCommands.BuildImagePruneArguments(host));
        Line(PruneCommands.BuildBuilderPruneArguments(host, DiskPolicy.BuildCacheKeepArgument));
        writer.WriteLine($"  # release the box's lock, then {slug}'s own");
    }

    /// <summary>The dry run's migration step: the new image asked, then — when anything is pending — migrated on its own.</summary>
    private void PrintMigrationPlan(TextWriter writer, string host, string slug, string? domain, IReadOnlyList<string> redacted)
    {
        void Line(IReadOnlyList<string> args) => writer.WriteLine($"  docker {string.Join(' ', args)}");

        writer.WriteLine("  # ask the new image what it would migrate; an exclusive migration stops (and keeps) the running version first:");
        Line(BuildPendingMigrationsArguments(host, slug, domain, redacted));
        writer.WriteLine($"  # when any is pending: migrate as a step of its own before the app starts, its output followed (up to {Cli.StopTimeout.Format(Deadlines.Migrate)}):");
        Line(BuildMigrateArguments(host, slug, domain, redacted));
        Line(BuildLogsArguments(host, MigrateContainer(slug), "all", follow: true));
    }

    /// <summary>The dry run's gate on a started container: running, its health path, then its readiness path.</summary>
    private void PrintGatePlan(TextWriter writer, string host, string container, int containerPort, bool healthEnabled, string healthPath)
    {
        void Line(IReadOnlyList<string> args) => writer.WriteLine($"  docker {string.Join(' ', args)}");

        Line(BuildInspectRunningArguments(host, container));
        if (healthEnabled)
        {
            Line(BuildHealthCheckArguments(host, container, healthPath, containerPort));
        }

        if (ReadyPath is { } ready)
        {
            Line(BuildHealthCheckArguments(host, container, ready, containerPort));
        }
    }

    /// <summary>
    /// The dry run's build: here, for the box's platform, then sent over — or on the box without a Linux engine here.
    /// Returns the release the container is told, representative (the real one is the UTC moment the deploy starts),
    /// or <c>null</c> when <c>--env</c> names it.
    /// </summary>
    private static string? PrintBuildPlan(TextWriter writer, string host, string slug, string dockerfile, string contextDir, IReadOnlyList<string> env)
    {
        void Line(IReadOnlyList<string> args) => writer.WriteLine($"  docker {string.Join(' ', args)}");

        var given = ReleaseName.Given(env);
        var label = given ?? "v<yy.MM.dd.HH.mm.ss>";
        writer.WriteLine("  # build here, for the box's platform (asked of both engines), then send the image over, compressed:");
        Line(BuildPlatformArguments(host: null));
        Line(BuildPlatformArguments(host));
        Line(BuildLocalBuildArguments(slug, "linux/<box arch>", dockerfile, contextDir, label));
        writer.WriteLine($"  # (on GitHub Actions: on the runner's own BuildKit, `{RunnerBuildCache.Builder}`, with the build cache the workflow keeps in $RUNNER_TEMP/{RunnerBuildCache.Root})");
        Line(BuildRetagArguments(host, slug, CurrentTag, PreviousTag));
        writer.WriteLine($"  docker {string.Join(' ', BuildSaveArguments(slug))} | gzip | docker {string.Join(' ', BuildLoadArguments(host))}");
        Line(BuildRetagArguments(host, slug, CurrentTag, "latest"));
        Line(BuildLocalImageRemoveArguments(slug));
        writer.WriteLine("  # (with no Linux Docker engine here, the image is built on the box instead:)");
        Line(BuildBuildArguments(host, slug, dockerfile, contextDir, label));
        return given is null ? label : null;
    }

    /// <summary>The dry run's part under the box's deploy lock: the proxy, this app's file, the reload and the check.</summary>
    private void PrintSwitchPlan(TextWriter writer, string host, string slug, string domain, string container, string checkPath, DnsProvider? dns)
    {
        void Line(IReadOnlyList<string> args) => writer.WriteLine($"  docker {string.Join(' ', args)}");

        writer.WriteLine("  # take the box's deploy lock (released at the end, and by itself after its lease):");
        Line(BuildLockArguments(host, slug));
        if (dns is null)
        {
            writer.WriteLine("  # when the box has no proxy yet:");
            Line(BuildCaddyRunArguments(host, Network));
        }
        else
        {
            // Only when the proxy hasn't got the provider yet; the credentials stay in their file, named by placeholder.
            writer.WriteLine($"  # when the proxy has no {dns.Name} DNS provider yet: build {dns.Image} if absent, replace rask-caddy with:");
            Line(BuildCaddyRunArguments(host, Network, dns, "<dns-env-file>"));
        }

        var fragment = CaddySites.FragmentPath(slug);
        writer.WriteLine("  # read the live containers again, then write only this app's routes (copied beside, moved over):");
        Line(BuildListArguments(host));
        Line(BuildProxyCopyArguments(host, $"<tmp>/rask-{slug}.caddy", $"{fragment}.tmp-<id>"));
        Line(BuildProxyMoveArguments(host, $"{fragment}.tmp-<id>", fragment));
        writer.WriteLine($"  # (a box still on one shared Caddyfile moves to {CaddySites.ImportLine} first)");
        Line(BuildCaddyReloadArguments(host));
        writer.WriteLine($"  # check through the proxy that {SiteDomains.Primary(domain)} reaches {container}, else put the routes back:");
        Line(BuildAdminConfigArguments(host));
        Line(BuildThroughProxyArguments(host, CaddyRouteCheck.ProbeHost(SiteDomains.Primary(domain)), checkPath));
        writer.WriteLine("  # release the box's lock; under the app's own, stop the previous color — it finishes its running jobs first:");
        Line(BuildStopArguments(host, $"{slug}-<previous color>", StopBudget));
        writer.WriteLine("  # then remove it");
    }

    /// <summary>
    /// Just the machine, for display, DNS hints and <c>ssh-keyscan</c> — no <c>user@</c>, and no
    /// <c>:port</c>. Delegates to <see cref="SshTarget"/> rather than re-deriving it: hand-stripping
    /// only the <c>user@</c> left the port attached, which silently produced a broken
    /// <c>ssh-keyscan box:2222</c> (→ an empty known_hosts secret → every CI deploy failing) and URLs
    /// like <c>http://box:2222:9000</c>.
    /// </summary>
    private static string HostName(string host) =>
        SshTarget.TryParse(host, out var target, out _) ? target.Host : host;
}
