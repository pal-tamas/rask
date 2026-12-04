using System.Globalization;
using static Rask.Cli.Commands.DeployCommand;
using static Rask.Cli.Commands.DeployEnvironment;

namespace Rask.Cli.Commands;

/// <summary>The <c>docker</c> argument lists a deploy runs against a remote host, built without side effects.</summary>
internal static class DockerCommands
{
    /// <summary>
    /// Build the image. Tagged <c>:current</c> (what containers are started from, and what the next deploy
    /// will move aside to <c>:previous</c>) and <c>:latest</c>, which is kept purely so the box still reads
    /// the way a person expects when they run <c>docker images</c> themselves.
    /// </summary>
    internal static IReadOnlyList<string> BuildBuildArguments(string host, string slug, string dockerfile, string contextDir, string? release = null) =>
        [.. Prefix(host), "build", "-t", $"{slug}:{CurrentTag}", "-t", $"{slug}:latest", .. ReleaseLabel(release), "-f", dockerfile, contextDir];

    /// <summary>
    /// Build the image <em>here</em>, for the box's <paramref name="platform"/> (<c>linux/amd64</c>), so the box spends
    /// no memory or CPU on it. Tagged <c>:current</c> only: it is sent to the box under that tag, and the box adds
    /// <c>:latest</c> itself, so no tag of the developer's own (<c>docker build -t app .</c>) is touched here.
    /// </summary>
    internal static IReadOnlyList<string> BuildLocalBuildArguments(string slug, string platform, string dockerfile, string contextDir, string? release = null) =>
        ["build", "--platform", platform, "-t", $"{slug}:{CurrentTag}", .. ReleaseLabel(release), "-f", dockerfile, contextDir];

    /// <summary>Is the runner's BuildKit builder (<see cref="RunnerBuildCache.Builder"/>) already there? It is once per job.</summary>
    internal static IReadOnlyList<string> BuildRunnerBuilderInspectArguments() =>
        ["buildx", "inspect", RunnerBuildCache.Builder];

    /// <summary>
    /// Start the runner's BuildKit in a container of its own: the engine's built-in builder can export no cache.
    /// <c>--bootstrap</c> starts it now, so a runner that cannot run it is found before the build, not in it.
    /// </summary>
    internal static IReadOnlyList<string> BuildRunnerBuilderCreateArguments() =>
        ["buildx", "create", "--name", RunnerBuildCache.Builder, "--driver", "docker-container", "--bootstrap"];

    /// <summary>
    /// The runner's build: <see cref="BuildLocalBuildArguments"/> on the runner's own BuildKit, reading the layer cache
    /// the last deploy left (when there is one) and writing this build's beside it, then loaded into the engine so the
    /// image is sent to the box as any other. A cache that cannot be written never fails the build; one restored for these
    /// same inputs (<see cref="RunnerBuildCache.Unchanged"/>) is not written at all.
    /// </summary>
    internal static IReadOnlyList<string> BuildRunnerBuildArguments(RunnerBuildCache cache, bool cached, string slug, string platform, string dockerfile, string contextDir, string? release = null) =>
    [
        "buildx", "build", "--builder", RunnerBuildCache.Builder, "--platform", platform, "-t", $"{slug}:{CurrentTag}", .. ReleaseLabel(release), "--load",
        .. cached ? ["--cache-from", $"type=local,src={cache.Layers}"] : Array.Empty<string>(),
        .. cache.Unchanged ? Array.Empty<string>() : ["--cache-to", $"type=local,dest={cache.NextLayers},mode=max,ignore-error=true"],
        "-f", dockerfile, contextDir,
    ];

    /// <summary>Fill the runner builder's cache mounts from the folders the last deploy saved (<see cref="CacheMountTransfer.Inbound"/>).</summary>
    internal static IReadOnlyList<string> BuildMountsInArguments(RunnerBuildCache cache, string nonce) =>
        ["buildx", "build", "--builder", RunnerBuildCache.Builder, "--build-arg", $"{CacheMountTransfer.Nonce}={nonce}", "--output", "type=cacheonly", "-f", Path.Combine(cache.Transfer, "inbound.Dockerfile"), cache.Mounts];

    /// <summary>Copy the runner builder's cache mounts out as folders for the next deploy (<see cref="CacheMountTransfer.Outbound"/>).</summary>
    internal static IReadOnlyList<string> BuildMountsOutArguments(RunnerBuildCache cache, string nonce) =>
        ["buildx", "build", "--builder", RunnerBuildCache.Builder, "--build-arg", $"{CacheMountTransfer.Nonce}={nonce}", "--output", $"type=local,dest={cache.NextMounts}", "-f", Path.Combine(cache.Transfer, "outbound.Dockerfile"), cache.Transfer];

    /// <summary>The Docker engine's platform, <c>linux/amd64</c> — this machine's with no host, else the box's.</summary>
    internal static IReadOnlyList<string> BuildPlatformArguments(string? host) =>
        [.. host is null ? [] : Prefix(host), "version", "--format", "{{.Server.Os}}/{{.Server.Arch}}"];

    /// <summary>The image built here, written out as a tar stream — the sending end of the shipment.</summary>
    internal static IReadOnlyList<string> BuildSaveArguments(string slug) =>
        ["save", $"{slug}:{CurrentTag}"];

    /// <summary>The box reading that stream (gzip-compressed on the way) into its own image store, tags and all.</summary>
    internal static IReadOnlyList<string> BuildLoadArguments(string host) =>
        [.. Prefix(host), "load"];

    /// <summary>The copy built here, removed once it is on the box: the build cache keeps what the next build reuses.</summary>
    internal static IReadOnlyList<string> BuildLocalImageRemoveArguments(string slug) =>
        ["image", "rm", $"{slug}:{CurrentTag}"];

    /// <summary>The release a run's image was built as (<see cref="ReleaseName.Label"/>); empty for an image built without one.</summary>
    internal static IReadOnlyList<string> BuildReleaseLabelArguments(string host, string slug, string tag) =>
        [.. Prefix(host), "image", "inspect", "--format", $"{{{{index .Config.Labels \"{ReleaseName.Label}\"}}}}", $"{slug}:{tag}"];

    private static string[] ReleaseLabel(string? release) =>
        release is null ? [] : ["--label", $"{ReleaseName.Label}={release}"];

    /// <summary>Move the live image aside before a build overwrites its tag, so it can be rolled back to.</summary>
    internal static IReadOnlyList<string> BuildRetagArguments(string host, string slug, string from, string to) =>
        [.. Prefix(host), "tag", $"{slug}:{from}", $"{slug}:{to}"];

    /// <summary>Does this tag exist on the host? Used to tell "nothing to roll back to" from a failure.</summary>
    internal static IReadOnlyList<string> BuildImageExistsArguments(string host, string slug, string tag) =>
        [.. Prefix(host), "image", "inspect", "--format", "{{.Id}}", $"{slug}:{tag}"];

    internal static IReadOnlyList<string> BuildNetworkCreateArguments(string host, string network) =>
        [.. Prefix(host), "network", "create", network];

    /// <summary>
    /// The <c>docker run</c> for an app container. Runtime environment goes in through
    /// <paramref name="envFilePath"/> when there is one: <c>--env-file</c> is read by the local docker CLI,
    /// so the values never appear in this machine's process table the way <c>-e KEY=VALUE</c> does. Entries
    /// whose value spans lines can't be expressed in that format and stay inline.
    /// </summary>
    internal static IReadOnlyList<string> BuildRunArguments(string host, string slug, string? domain, string? color, int port, IReadOnlyList<string> env, int containerPort = DefaultContainerPort, string tag = CurrentTag, string? envFilePath = null, string redirects = "", TimeSpan? stopTimeout = null, string? release = null, string? rewrote = null, IReadOnlyList<string>? volumes = null)
    {
        var args = new List<string>(Prefix(host)) { "run", "-d" };

        // Container-runtime hygiene for a box that is expected to run unattended for months:
        //  • json-file logs are unbounded by default, and a chatty app filling the disk takes the whole
        //    host down with it — including every other app sharing the box.
        //  • no-new-privileges stops a compromised process gaining rights via setuid binaries. It costs
        //    nothing here: nothing a Rask app does needs to escalate.
        args.AddRange(["--log-opt", "max-size=10m", "--log-opt", "max-file=3", "--security-opt", "no-new-privileges"]);
        AddPlacementArguments(args, slug, domain, color, port, containerPort);

        // The CLI's own defaults are inline -e, and docker lets an inline -e beat --env-file — so a default the
        // user also sets would override the user's value whenever theirs travels in the env file. A default the
        // user's environment already names is therefore not emitted at all, and their value wins on either transport.
        var defaults = new RunDefaults(args, env);
        AddProxyDefaults(defaults, domain);

        // The names the proxy redirects to this app, read back from the label to regenerate the Caddyfile like the
        // domains are. Only when there are some, so a container without redirects is labelled exactly as before.
        if (domain is not null && redirects.Length > 0)
        {
            args.AddRange(["--label", $"{RedirectLabel}={redirects}"]);
        }

        // The migrations this deploy ran that rewrote what the rows hold: `rask deploy rollback` reads them back off the
        // serving container and refuses to start the version before them on the rewritten rows.
        if (!string.IsNullOrEmpty(rewrote))
        {
            args.AddRange(["--label", $"{RewroteLabel}={rewrote}"]);
        }

        AddAppDefaults(args, defaults, slug, stopTimeout, release);

        // The host directories the app asked for ("volumes"): a database server's backup staging directory, say.
        foreach (var volume in volumes ?? [])
        {
            args.AddRange(["-v", volume]);
        }

        if (envFilePath is not null)
        {
            args.AddRange(["--env-file", envFilePath]);
        }

        // With an env file, only the entries it cannot carry are still passed inline.
        foreach (var entry in env.Where(entry => envFilePath is null || !CanGoInEnvFile(entry)))
        {
            args.AddRange(["-e", entry]);
        }

        args.Add($"{slug}:{tag}");
        return args;
    }

    /// <summary>
    /// The app's image asked <c>rask db pending</c> (<c>dotnet App.dll rask db pending</c>) in a one-off container: the
    /// app's environment, data volume and — in domain mode — network, so it reaches the database the app will, and
    /// nothing else of a running app (no port, no labels, no restart). Named, so a deploy that gives up on an image that
    /// never answers can remove it.
    /// </summary>
    internal static IReadOnlyList<string> BuildPendingMigrationsArguments(string host, string slug, string? domain, IReadOnlyList<string> env, string tag = CurrentTag, string? envFilePath = null) =>
        BuildAppCommandArguments(host, slug, PendingMigrationsContainer(slug), domain, env, $"{slug}:{tag}", envFilePath, ["rask", "db", "pending"]);

    /// <summary>
    /// The image of the RUNNING version asked <c>rask jobs busy</c> (<c>dotnet App.dll rask jobs busy</c>) in a one-off
    /// container, as <see cref="BuildPendingMigrationsArguments"/> asks the new one: the running version's model is the one
    /// the database has, so it reads the jobs table as it stands.
    /// </summary>
    /// <param name="host">The box.</param>
    /// <param name="slug">The app.</param>
    /// <param name="domain">The domain in domain mode — the one-off joins the app's network — or null.</param>
    /// <param name="env">The app's environment.</param>
    /// <param name="image">The running container's image id (<see cref="BuildImageOfArguments"/>).</param>
    /// <param name="envFilePath">The env file carrying the values, when there is one.</param>
    internal static IReadOnlyList<string> BuildJobsBusyArguments(string host, string slug, string? domain, IReadOnlyList<string> env, string image, string? envFilePath = null) =>
        BuildAppCommandArguments(host, slug, JobsBusyContainer(slug), domain, env, image, envFilePath, ["rask", "jobs", "busy"]);

    /// <summary>The one-off container <see cref="BuildJobsBusyArguments"/> runs.</summary>
    internal static string JobsBusyContainer(string slug) => $"{slug}-jobs-busy";

    /// <summary>The image <paramref name="container"/> runs, by id — fails for a container that is not there.</summary>
    internal static IReadOnlyList<string> BuildImageOfArguments(string host, string container) =>
        [.. Prefix(host), "inspect", "--format", "{{.Image}}", container];

    /// <summary>
    /// The new image's <c>rask db migrate</c> as a deploy step of its own, before the app starts: the same one-off shape as
    /// <see cref="BuildPendingMigrationsArguments"/>, but detached and kept (no <c>--rm</c>) — the deploy follows its
    /// output, reads its exit code, and a failed one stays on the box, its log with it, until the next deploy's step.
    /// </summary>
    /// <param name="host">The box.</param>
    /// <param name="slug">The app.</param>
    /// <param name="domain">The domain in domain mode — the one-off joins the app's network — or null.</param>
    /// <param name="env">The app's environment.</param>
    /// <param name="tag">The image tag to migrate with.</param>
    /// <param name="envFilePath">The env file carrying the values, when there is one.</param>
    /// <param name="container">The one-off's name: <see cref="MigrateContainer"/>, or <see cref="RehearsalContainer"/> for a rehearsal.</param>
    internal static IReadOnlyList<string> BuildMigrateArguments(string host, string slug, string? domain, IReadOnlyList<string> env, string tag = CurrentTag, string? envFilePath = null, string? container = null) =>
        BuildAppCommandArguments(host, slug, container ?? MigrateContainer(slug), domain, env, $"{slug}:{tag}", envFilePath, ["rask", "db", "migrate"], detached: true);

    /// <summary>The one-off container <see cref="BuildMigrateArguments"/> runs.</summary>
    internal static string MigrateContainer(string slug) => $"{slug}-migrate";

    /// <summary>Where the running version waits, stopped, while an exclusive migration runs and the new version proves itself.</summary>
    internal static string HeldContainer(string slug) => $"{slug}-held";

    /// <summary>Where a new version that did not come up is kept, stopped, with its log — until the next one that fails.</summary>
    internal static string FailedContainer(string slug) => $"{slug}-failed";

    /// <summary>Renames a container — a stopped one keeps its log, its volume and its image under the new name.</summary>
    internal static IReadOnlyList<string> BuildRenameArguments(string host, string container, string name) =>
        [.. Prefix(host), "rename", container, name];

    /// <summary>Starts a stopped container again, as it was.</summary>
    internal static IReadOnlyList<string> BuildStartArguments(string host, string container) =>
        [.. Prefix(host), "start", container];

    /// <summary>Copies a local directory into <paramref name="container"/> at <paramref name="path"/> — a volume it mounts, too, while it is stopped.</summary>
    internal static IReadOnlyList<string> BuildCopyIntoArguments(string host, string localDirectory, string container, string path) =>
        [.. Prefix(host), "cp", localDirectory, $"{container}:{path}"];

    // One of the app's own commands (AppCommand) in a one-off container of `image`: the app's environment, data volume and
    // — in domain mode — network, and nothing else of a running app (no port, no labels, no restart).
    private static List<string> BuildAppCommandArguments(
        string host, string slug, string container, string? domain, IReadOnlyList<string> env, string image, string? envFilePath, IReadOnlyList<string> command, bool detached = false)
    {
        var args = new List<string>(Prefix(host)) { "run" };
        args.AddRange(detached ? ["-d", "--name", container] : ["--rm", "--name", container]);
        if (domain is not null)
        {
            args.AddRange(["--network", Network]);
        }

        var defaults = new RunDefaults(args, env);
        AddAppDefaults(args, defaults, slug, stopTimeout: null, release: null);
        if (envFilePath is not null)
        {
            args.AddRange(["--env-file", envFilePath]);
        }

        foreach (var entry in env.Where(entry => envFilePath is null || !CanGoInEnvFile(entry)))
        {
            args.AddRange(["-e", entry]);
        }

        args.Add(image);
        args.AddRange(command);
        return args;
    }

    /// <summary>The names of <paramref name="slug"/>'s running containers — one, or two while a deploy swaps colours.</summary>
    internal static IReadOnlyList<string> BuildRunningAppArguments(string host, string slug) =>
        [.. Prefix(host), "ps", "--filter", $"label=rask.app={slug}", "--filter", "status=running", "--format", "{{.Names}}"];

    /// <summary>The entrypoint <paramref name="container"/> was started with, as JSON (<c>["dotnet","App.dll"]</c>).</summary>
    internal static IReadOnlyList<string> BuildEntrypointArguments(string host, string container) =>
        [.. Prefix(host), "inspect", "--format", "{{json .Config.Entrypoint}}", container];

    /// <summary>
    /// The app's own <c>rask …</c> <paramref name="command"/> run inside the running <paramref name="container"/>
    /// (<see cref="AppExec"/>): its entrypoint, then the command, with <paramref name="envFilePath"/>'s values added.
    /// </summary>
    internal static IReadOnlyList<string> BuildAppExecArguments(
        string host, string container, IReadOnlyList<string> entrypoint, IReadOnlyList<string> command, string? envFilePath = null) =>
        [.. Prefix(host), "exec", .. envFilePath is null ? Array.Empty<string>() : ["--env-file", envFilePath], container, .. entrypoint, "rask", .. command];

    /// <summary>The one-off container a deploy's migration rehearsal runs the new image's migrations in, against a copy.</summary>
    internal static string RehearsalContainer(string slug) => $"{slug}-rehearsal";

    /// <summary>The one-off container <see cref="BuildPendingMigrationsArguments"/> runs.</summary>
    internal static string PendingMigrationsContainer(string slug) => $"{slug}-pending-migrations";

    // What every app container gets: its environment, its shutdown budget, its data volume and the stores on it, its release.
    private static void AddAppDefaults(List<string> args, RunDefaults defaults, string slug, TimeSpan? stopTimeout, string? release)
    {
        // ASPNETCORE_ENVIRONMENT is what selects appsettings.Production.json and turns off the developer
        // exception page; relying on the base image's default left a deployed app in whatever environment
        // the image happened to assume.
        defaults.Add("ASPNETCORE_ENVIRONMENT", "Production");

        // The app's own shutdown budget, cut from the same stopTimeout the retiring `docker stop -t` waits for, so
        // the app gives up (and cancels a job still running) before the SIGKILL lands. See ShutdownBudget.
        var hostShutdown = ShutdownBudget.HostShutdownSeconds(stopTimeout ?? ShutdownBudget.DefaultStopTimeout);
        defaults.Add("ASPNETCORE_SHUTDOWNTIMEOUTSECONDS", hostShutdown.ToString(CultureInfo.InvariantCulture));

        // Persist the SQLite database on a per-app named volume so it survives container replacement — every
        // deploy runs a fresh container, and without this the DB (in the container's writable layer) would be
        // destroyed on every redeploy. Point the app at it via Rask:ConnectionStrings:App, which every Rask
        // database battery reads; the volume is shared by both blue/green colors so the swap keeps the same
        // database. The volume stays mounted when the user points the app elsewhere: it is cheap and a log
        // store or upload directory may still use it.
        args.AddRange(["-v", $"{slug}-data:/data"]);
        defaults.Add("Rask__ConnectionStrings__App", "Data Source=/data/app.db");

        // The log store keeps a file of its own, so it needs its own pointer onto the same volume — without
        // this it would land in the container's writable layer and be destroyed by the very restart it
        // exists to survive. Harmless on an app that doesn't use Rask.Logging: nothing reads the value.
        defaults.Add("Rask__ConnectionStrings__Logs", "Data Source=/data/logs.db");

        // The release /version answers. A release the user named comes as null here, and is skipped as a default anyway.
        if (release is not null)
        {
            defaults.Add(ReleaseName.Key, release);
        }
    }

    // Port mode publishes the container straight to the host; domain mode puts it on the proxy's network as
    // one color of a blue/green pair, labelled so the Caddyfile can be regenerated from the live containers.
    private static void AddPlacementArguments(List<string> args, string slug, string? domain, string? color, int port, int containerPort)
    {
        if (domain is null)
        {
            args.AddRange(["--name", slug, "--restart", "unless-stopped", "-p", $"{port}:{containerPort}"]);

            // Labelled like a domain-mode container (minus a domain, so BuildRoutingMap skips it): without
            // this a port-mode deploy is invisible to the host inventory, so switching an app to --domain
            // would strand its old container running forever.
            args.AddRange(["--label", "rask.managed=true", "--label", $"rask.app={slug}", "--label", $"rask.port={containerPort.ToString(CultureInfo.InvariantCulture)}"]);
        }
        else
        {
            args.AddRange(["--name", $"{slug}-{color}", "--restart", "unless-stopped", "--network", Network]);
            args.AddRange(["--label", "rask.managed=true", "--label", $"rask.app={slug}", "--label", $"rask.domain={domain}", "--label", $"rask.color={color}"]);
            args.AddRange(["--label", $"rask.port={containerPort.ToString(CultureInfo.InvariantCulture)}"]);
        }
    }

    // Domain mode only: Caddy is in front of the container.
    private static void AddProxyDefaults(RunDefaults defaults, string? domain)
    {
        if (domain is null)
        {
            return;
        }

        // Caddy terminates TLS in front of this container, so the app trusts its forwarded headers — without
        // this Request.Scheme is "http", HSTS never emits and every visitor has the proxy's address. Only in
        // this mode: a port-mode container is reached directly, where trusting them lets a client forge its IP.
        defaults.Add("Rask__BehindProxy", "true");

        // The address emailed links (confirm, reset) point at. Outside Development the app will not take it
        // from the request, whose Host header anyone can set, so without this no such email goes out. With several
        // domains the links name the first, the one the app is primarily known by.
        defaults.Add("Rask__Auth__PublicOrigin", $"https://{SiteDomains.Primary(domain)}");
    }

    /// <summary>
    /// Gracefully stop a container: SIGTERM, then SIGKILL after <paramref name="stopTimeout"/> — the app's stop
    /// budget. Docker returns as soon as the app exits, so the budget is a ceiling: the app claims no new job, finishes
    /// the running ones, checkpoints SQLite's WAL and lets Litestream flush. A plain <c>rm -f</c> (SIGKILL) would cut
    /// all of that.
    /// </summary>
    internal static IReadOnlyList<string> BuildStopArguments(string host, string container, TimeSpan stopTimeout) =>
        [.. Prefix(host), "stop", "-t", ((int)stopTimeout.TotalSeconds).ToString(CultureInfo.InvariantCulture), container];

    /// <summary>SIGKILL a container whose stop budget has run out — only when <c>docker stop</c> could not do it itself.</summary>
    internal static IReadOnlyList<string> BuildKillArguments(string host, string container) =>
        [.. Prefix(host), "kill", container];

    /// <summary>How a stopped container ended: <c>137</c> when the SIGKILL at the end of its budget did it.</summary>
    internal static IReadOnlyList<string> BuildExitCodeArguments(string host, string container) =>
        [.. Prefix(host), "inspect", "--format", "{{.State.ExitCode}}", container];

    /// <summary>The label on an app container naming the migrations its deploy ran that rewrote what the rows hold.</summary>
    internal const string RewroteLabel = "rask.rewrote";

    /// <summary>The label on an app container naming the hosts the proxy redirects to it (<c>--redirect</c>).</summary>
    internal const string RedirectLabel = "rask.redirect";

    /// <summary>
    /// Start the shared proxy. With a <paramref name="dns"/> provider it runs the image built with that provider's module,
    /// carries the credentials from <paramref name="dnsEnvFile"/> in its environment (read by the local docker CLI, so they
    /// are never on a command line), and is labelled with the provider, which is how a later deploy — CI's, with no
    /// credentials at all — knows to keep it. Same name, network, ports, restart policy and data volume either way, so
    /// the certificates already issued carry over.
    /// </summary>
    internal static IReadOnlyList<string> BuildCaddyRunArguments(string host, string network, DnsProvider? dns = null, string? dnsEnvFile = null)
    {
        var args = new List<string>(Prefix(host))
        {
            "run", "-d", "--name", CaddyContainer, "--restart", "unless-stopped",
            "--network", network, "-p", "80:80", "-p", "443:443", "-v", "rask-caddy-data:/data",
        };

        if (dns is null)
        {
            args.Add(CaddyImage);
            return args;
        }

        args.AddRange(["--label", $"{DnsProvider.Label}={dns.Name}"]);
        if (dnsEnvFile is not null)
        {
            args.AddRange(["--env-file", dnsEnvFile]);
        }

        args.Add(dns.Image);
        return args;
    }

    /// <summary>The DNS provider the running proxy was built with — empty for the stock image; a failure when there is no proxy.</summary>
    internal static IReadOnlyList<string> BuildCaddyDnsLabelArguments(string host) =>
        [.. Prefix(host), "inspect", "--format", $"{{{{index .Config.Labels \"{DnsProvider.Label}\"}}}}", CaddyContainer];

    /// <summary>Build the proxy image with <paramref name="dns"/>'s module, from a context holding just its Dockerfile.</summary>
    internal static IReadOnlyList<string> BuildCaddyImageArguments(string host, DnsProvider dns, string contextDir) =>
        [.. Prefix(host), "build", "-t", dns.Image, contextDir];

    internal static IReadOnlyList<string> BuildListArguments(string host) =>
    [
        .. Prefix(host), "ps", "--filter", "label=rask.managed=true",
        "--format", "{{.Names}}\t{{.Label \"rask.app\"}}\t{{.Label \"rask.domain\"}}\t{{.Label \"rask.color\"}}\t{{.Label \"rask.port\"}}\t{{.Label \"rask.redirect\"}}\t{{.Label \"rask.rewrote\"}}",
    ];

    internal static IReadOnlyList<string> BuildInspectRunningArguments(string host, string container) =>
        [.. Prefix(host), "inspect", "--format", "{{.State.Running}}", container];

    /// <summary>
    /// An ephemeral <c>curl</c> container joined to <paramref name="container"/>'s network namespace, hitting
    /// the app on <c>localhost:8080</c>. <c>--rm</c> cleans it up; <c>-f</c> makes a <c>&gt;= 400</c> response a
    /// non-zero exit; <c>-m 5</c> bounds a hung connect. Exit 0 ⇒ the app answered a success status.
    /// </summary>
    internal static IReadOnlyList<string> BuildHealthCheckArguments(string host, string container, string healthPath, int containerPort = DefaultContainerPort) =>
    [
        .. Prefix(host), "run", "--rm", "--network", $"container:{container}", CurlImage,
        "-fsS", "-m", "5", $"http://localhost:{containerPort}{healthPath}",
    ];

    internal static IReadOnlyList<string> BuildLogsArguments(string host, string container, string tail = "50", bool follow = false, bool timestamps = false)
    {
        var args = new List<string>(Prefix(host)) { "logs", "--tail", tail };
        if (follow)
        {
            args.Add("--follow");
        }

        if (timestamps)
        {
            args.Add("--timestamps");
        }

        args.Add(container);
        return args;
    }

    internal static IReadOnlyList<string> BuildRemoveArguments(string host, string container) =>
        [.. Prefix(host), "rm", "-f", container];

    internal static IReadOnlyList<string> BuildCaddyReloadArguments(string host) =>
        [.. Prefix(host), "exec", CaddyContainer, "caddy", "reload", "--config", CaddySites.BasePath, "--adapter", "caddyfile"];

    internal static string[] Prefix(string host) => ["-H", $"ssh://{host}"];
}
