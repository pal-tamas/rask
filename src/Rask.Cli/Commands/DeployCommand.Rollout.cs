using System.Globalization;
using static Rask.Cli.Commands.CaddyRouting;
using static Rask.Cli.Commands.DeployEnvironment;
using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

internal sealed partial class DeployCommand
{
    private async Task<int> RunPlanAsync(DeployPlan plan, CancellationToken cancellationToken)
    {
        // Pure scaffolding — never touches the host, so it works offline and before the box exists.
        if (plan.Parsed.HasFlag("github-actions"))
        {
            // The workflow reads host/domain/port from .rask/deploy.json, so it must exist before the
            // job ever runs. Writing it here means `rask deploy --github-actions` works as the FIRST
            // thing you do in a repo, rather than emitting a workflow that can't resolve a host.
            if (!plan.DryRun)
            {
                PersistPlan(plan);
            }

            return WriteGitHubActionsWorkflow(plan.SshTarget, plan.Slug, plan.DryRun);
        }

        // A deploy from a machine whose CLI was upgraded moves the CI workflow's pinned CLI with it.
        if (plan.Action is null)
        {
            RefreshWorkflowPin(plan.DryRun);
        }

        if (plan.DryRun)
        {
            PrintPlan(plan.Host, plan.Slug, plan.Domain, plan.Port, plan.ContainerPort, plan.Dockerfile, plan.ContextDir, plan.Env, plan.HealthEnabled, plan.HealthPath, plan.Redirects, plan.Dns, plan.Prunes);
            return 0;
        }

        var (prepared, tunnel) = await PrepareWithTunnelAsync(plan, cancellationToken).ConfigureAwait(false);
        if (!prepared)
        {
            return 1;
        }

        _tunnel.Tunnel = tunnel;
        try
        {
            return await RunActionAsync(plan, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _tunnel.Tunnel = null;
            await CloseAsync((tunnel, null)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Get the box ready, and the one SSH connection a deploy or rollback sends its docker calls over (status and logs
    /// make one call, so they open none). With --no-setup-host the box is never changed and nothing is asked, so the
    /// connection opens while the box is probed rather than after: two logins at once, not one after the other.
    /// </summary>
    private async Task<(bool Prepared, DockerTunnel? Tunnel)> PrepareWithTunnelAsync(DeployPlan plan, CancellationToken cancellationToken)
    {
        var tunnels = plan.Action is null or "rollback";
        var early = tunnels && plan.SetupMode == SetupMode.Disabled ? OpenTunnelAsync(plan.Host, cancellationToken) : null;
        var prepared = false;
        try
        {
            prepared = await PrepareHostAsync(plan, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Unreachable box, or the deploy stopped: the early connection has nothing to carry.
            if (!prepared && early is not null)
            {
                await CloseQuietlyAsync(early).ConfigureAwait(false);
            }
        }

        if (!prepared || !tunnels)
        {
            return (prepared, null);
        }

        var (tunnel, failure) = await (early ?? OpenTunnelAsync(plan.Host, cancellationToken)).ConfigureAwait(false);
        if (tunnel is null && failure is not null)
        {
            Console.WriteLine($"  Could not keep one SSH connection open to {HostName(plan.Host)} ({failure}) — each docker step connects on its own, which is slower.", ConsoleStyle.Dim);
        }

        return (true, tunnel);
    }

    private static async Task CloseAsync((DockerTunnel? Tunnel, string? Failure) opened)
    {
        if (opened.Tunnel is not null)
        {
            await opened.Tunnel.DisposeAsync().ConfigureAwait(false);
        }
    }

    // A connection opened for a deploy that isn't going ahead: closed if it opened, and whatever stopped it is not news.
    private static async Task CloseQuietlyAsync(Task<(DockerTunnel? Tunnel, string? Failure)> opening)
    {
        try
        {
            await CloseAsync(await opening.ConfigureAwait(false)).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The deploy was stopped; the open was stopped with it.
        }
    }

    /// <summary>
    /// The one SSH connection a deploy's docker calls share (see <see cref="DockerTunnel"/>), or why there is none — the
    /// caller says so, and every call then connects on its own as before. No failure when sharing is off.
    /// </summary>
    private async Task<(DockerTunnel? Tunnel, string? Failure)> OpenTunnelAsync(string host, CancellationToken cancellationToken)
    {
        if (!ShareSshConnection || OperatingSystem.IsWindows())
        {
            return default;
        }

        var wait = new ReadinessPoll { Interval = TimeSpan.FromMilliseconds(250), Timeout = TunnelTimeout, Clock = Clock, Sleep = ReadinessSleep };
        return await DockerTunnel.OpenAsync(_direct, host, wait, CreateTunnelDirectory, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> RunActionAsync(DeployPlan plan, CancellationToken cancellationToken)
    {
        // Only a deploy names a release; a rollback restores the one its image was built as.
        _release = null;
        return plan.Action switch
        {
            // A deploy and a rollback hold the app's lock throughout: two at once of one app would pick the same colour.
            null => await WithAppLockAsync(plan.Host, plan.Slug, () => BuildAndDeployAsync(plan, cancellationToken), cancellationToken).ConfigureAwait(false),
            "status" => await StatusAsync(plan.Host, plan.Slug, plan.Parsed.HasFlag("json"), cancellationToken).ConfigureAwait(false),
            "logs" => await LogsAsync(plan.Host, plan.Slug, plan.Parsed, cancellationToken).ConfigureAwait(false),
            _ => await WithAppLockAsync(
                plan.Host,
                plan.Slug,
                () => RollbackAsync(plan.Host, plan.Slug, plan.Domain, plan.Port, plan.ContainerPort, plan.Env, plan.HealthEnabled, plan.HealthPath, cancellationToken, plan.Redirects),
                cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>Checks the local docker CLI and the box, preparing the box when it isn't ready.</summary>
    private async Task<bool> PrepareHostAsync(DeployPlan plan, CancellationToken cancellationToken)
    {
        // Preflight: the local docker CLI is the client for every remote docker call, so it's required
        // even though nothing builds locally.
        if (!await DockerProbe.EnsureLocalAsync(_process, Console, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // Only a deploy builds; status, logs and rollback run images already on the box. Checked before the host
        // is touched, so a client that cannot build stops here rather than halfway through the build.
        if (plan.Action is null
            && !await DockerProbe.EnsureBuildxAsync(_process, Console, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // Probe the box and, if it isn't ready, offer to prepare it. This replaces the old
        // `docker -H ssh:// version` reachability check rather than adding to it — same one round-trip,
        // but it can tell "Docker isn't installed" from "you're not in the docker group".
        // HostSetup counts its asks rather than keeping a deadline: twenty a second apart, the window it always had.
        var setup = new HostSetup(Console, _process) { ReadinessDelay = ReadinessDelay, ReadinessAttempts = Math.Min(ReadinessAttempts, 20) };
        // ContainerPort rides along because the firewall has to allow the port *inside* the container:
        // Docker's DNAT rewrites the destination before any filter rule sees it. In domain mode nothing
        // but Caddy publishes a port, so there's none to pass.
        var ready = await setup.EnsureReadyAsync(
            plan.SshTarget,
            plan.BootstrapOptions! with { PublishedPort = plan.PublishedPort, ContainerPort = plan.Domain is null ? plan.ContainerPort : null },
            plan.SetupMode,
            cancellationToken).ConfigureAwait(false);
        if (ready is null)
        {
            return false;
        }

        // Setting up a bare box replaces the root login with a non-root one, so everything below —
        // and what we remember for next time — must use the new target, not what the user typed.
        var newHost = ready.Value.ToString();

        // Persisted the moment setup succeeds, NOT after a successful deploy. Host setup is
        // irreversible from the client's side: root SSH is now off, so `--host root@box` will never
        // work again. If we waited and the build failed (a broken Dockerfile — the likeliest outcome of
        // a first deploy), the new login would be lost and the user would be locked out of their own
        // box by a tool that had forgotten what it did to it.
        if (!string.Equals(newHost, plan.Host, StringComparison.Ordinal))
        {
            plan.Host = newHost;
            PersistPlan(plan);
            Console.WriteLine($"  Remembered {plan.Host} in {Path.Combine(".rask", "deploy.json")} — deploy as that from now on.", ConsoleStyle.Dim);
        }

        return true;
    }

    private async Task<int> BuildAndDeployAsync(DeployPlan plan, CancellationToken cancellationToken)
    {
        var (host, slug, env) = (plan.Host, plan.Slug, plan.Env);

        // Before anything moves — even the tags below — so a box too full to build on is left exactly as it was.
        if (!await HasRoomToBuildAsync(host, plan.Prunes, cancellationToken).ConfigureAwait(false))
        {
            return 1;
        }

        // The release is named once, when the deploy starts: the image is labelled with it and the container told it.
        _release = ReleaseName.Given(env) ?? ReleaseName.At(Clock.GetUtcNow());

        // The deploy mounts a volume and points the app at a SQLite file on it, and the graceful-stop
        // budget below exists so a replicator can flush before the container dies. Say plainly when there
        // is no replicator: the database is then a single copy on one disk, and the "the box is
        // disposable" story the docs tell is not true of this deployment.
        if (!env.Any(e => e.StartsWith("Rask__Litestream__ReplicaUrl=", StringComparison.Ordinal)))
        {
            Console.WriteErrorLine(
                "  ! No Litestream replica configured — this app's database exists only on this box's disk.",
                ConsoleStyle.Warning);
            await Console.Error.WriteLineAsync("    Turn on continuous backup:  rask deploy --env \"Rask:Litestream:ReplicaUrl=s3://your-bucket/app\"  (see docs/sqlite.md)", cancellationToken).ConfigureAwait(false);
        }

        // With --domain the deploy names the public origin itself. On a bare port it cannot know the address people
        // use (an ssh alias is not one), and the app will not guess it from a request, so emailed links stay off.
        if (plan.Domain is null && !env.Any(e => e.StartsWith("Rask__Auth__PublicOrigin=", StringComparison.Ordinal)))
        {
            Console.WriteErrorLine(
                "  ! No public address set — confirm and reset emails will not be sent until there is one.",
                ConsoleStyle.Warning);
            await Console.Error.WriteLineAsync("    Name it:  rask deploy --env \"Rask:Auth:PublicOrigin=http://your-host:" + plan.Port.ToString(CultureInfo.InvariantCulture) + "\"  (or deploy with --domain)", cancellationToken).ConfigureAwait(false);
        }

        if (!await BuildAndLandImageAsync(plan, cancellationToken).ConfigureAwait(false))
        {
            return 1;
        }

        var deployed = plan.Domain is null
            ? await DeployPortAsync(host, slug, plan.Port, plan.ContainerPort, env, plan.ProjectSetting, plan.EnvFile, plan.HealthEnabled, plan.HealthPath, cancellationToken).ConfigureAwait(false)
            : await DeployWithProxyAsync(host, slug, plan.Domain, plan.ContainerPort, env, plan.ProjectSetting, plan.EnvFile, plan.HealthEnabled, plan.HealthPath, cancellationToken, redirects: plan.Redirects, dns: plan.Dns, dnsEnvFile: plan.DnsEnvFile).ConfigureAwait(false);

        // Only once the new version serves (its health gate, and in domain mode the check through the proxy, passed),
        // still under this app's lock: what earlier deploys left behind goes. A failed deploy keeps everything.
        if (deployed == 0 && plan.Prunes)
        {
            await CleanUpHostAsync(host, slug, cancellationToken).ConfigureAwait(false);
        }
        else if (deployed == 0)
        {
            Console.WriteLine($"  Skipped the clean-up (--no-prune). `rask host clean --host {host}` runs it when you choose.", ConsoleStyle.Dim);
        }

        return deployed;
    }

    /// <summary>Build the image (here, or on the box), within the build's deadlines; when it doesn't build, say why. Nothing serving has moved.</summary>
    private async Task<bool> BuildImageAsync(DeployPlan plan, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var build = new ImageBuild(Console, _process, _workingDirectory, Deadlines);
        var end = await build.RunAsync(arguments, cancellationToken).ConfigureAwait(false);
        var config = Path.Combine(".rask", "deploy.json");
        switch (end)
        {
            case BuildEnd.Built:
                return true;
            case BuildEnd.WentQuiet:
                Console.WriteErrorLine($"The build printed nothing for {StopTimeout.Format(Deadlines.BuildIdle)} — stopped it. The previous version keeps serving.", ConsoleStyle.Error);
                await Console.Error.WriteLineAsync($"  Its last line: {build.LastLine ?? "(none)"}", cancellationToken).ConfigureAwait(false);
                await Console.Error.WriteLineAsync($"  A download inside the build most likely stalled, or the connection to {plan.Host} did; deploy again. A step silent that long by design needs a higher \"{DeployDeadlines.BuildIdleKey}\" in {config}.", cancellationToken).ConfigureAwait(false);
                return false;
            case BuildEnd.TimedOut:
                Console.WriteErrorLine($"The build ran past {StopTimeout.Format(Deadlines.Build)} — stopped it. The previous version keeps serving.", ConsoleStyle.Error);
                await Console.Error.WriteLineAsync($"  A build that needs longer needs a higher \"{DeployDeadlines.BuildKey}\" in {config}.", cancellationToken).ConfigureAwait(false);
                return false;
            default:
                Console.WriteErrorLine("Docker build failed — its output is above. Run `docker build .` locally to reproduce it, then deploy again.", ConsoleStyle.Error);
                return false;
        }
    }

    // ── The bare port path: stop-old-start-new (brief downtime — no proxy to swap behind). ──────────────
    private async Task<int> DeployPortAsync(string host, string slug, int port, int containerPort, IReadOnlyList<string> env, string? project, string? envFile, bool healthEnabled, string healthPath, CancellationToken cancellationToken, string tag = CurrentTag, bool persist = true, bool fallBack = true)
    {
        // Retire the old container gracefully — SIGTERM, WAL checkpoint, Litestream flush — before removing it. There
        // is no proxy to switch in this mode: the old container holds the port until it exits, so it gets the short
        // port-mode budget whatever stopTimeout says, and a job it is still running is cut. A no-op on a first deploy.
        if (string.Equals(tag, CurrentTag, StringComparison.Ordinal))
        {
            Console.WriteErrorLine(
                $"  ! A --port deploy stops the old container within {StopTimeout.Format(ShutdownBudget.PortModeStopTimeout)}: running jobs are cut there and run again on the new one. Deploy with --domain to let them finish (up to \"{StopTimeout.Key}\").",
                ConsoleStyle.Warning);
        }

        // The old container is stopped next, and what it runs with it: never uninterruptible work, which is waited out first.
        var deploying = fallBack && string.Equals(tag, CurrentTag, StringComparison.Ordinal);
        if (deploying && !await WaitOutWorkAsync(host, slug, domain: null, env, slug, cancellationToken).ConfigureAwait(false))
        {
            return 1;
        }

        // Port mode stops the old container first anyway; what an exclusive migration changes is the way back — once it
        // has run, `:previous` would misread the rewritten rows, so a failed start is not rolled back onto it.
        if ((deploying ? await StoppingForExclusiveAsync(host, slug, domain: null, env, tag, slug, cancellationToken).ConfigureAwait(false) : []) is not { } exclusive)
        {
            return 1;
        }

        Task<int> FailedStart(string reason) => exclusive.Count > 0
            ? StayDown(slug, exclusive, reason)
            : RestorePreviousAsync(host, slug, port, containerPort, env, healthEnabled, healthPath, tag, fallBack, reason, cancellationToken);

        await RetireContainerAsync(host, slug, ShutdownBudget.PortModeStopTimeout, cancellationToken, PortModeAdvice).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"Starting {slug} on port {port}…", cancellationToken).ConfigureAwait(false);
        if (await StartPortContainerAsync(host, slug, port, containerPort, env, tag, cancellationToken).ConfigureAwait(false) != 0)
        {
            Console.WriteErrorLine("Failed to start the container.", ConsoleStyle.Error);
            return 1;
        }

        if (!await WaitUntilRunningAsync(host, slug, cancellationToken).ConfigureAwait(false))
        {
            await DumpLogsAsync(host, slug, env, cancellationToken).ConfigureAwait(false);
            return await FailedStart("The new container did not stay running.").ConfigureAwait(false);
        }

        // There is no blue-green swap on a single published port — the old container is stopped before the
        // new one starts, so the downtime is real and documented. What is NOT acceptable is *staying* down:
        // on a bad image the gate used to report the failure and leave nothing serving. It now re-enters
        // with `:previous`, which is the last image that passed this same gate.
        if (healthEnabled && !await WaitUntilHealthyAsync(host, slug, healthPath, containerPort, cancellationToken).ConfigureAwait(false))
        {
            await DumpLogsAsync(host, slug, env, cancellationToken).ConfigureAwait(false);
            return await FailedStart(HealthFailureMessage(healthPath, rolledBack: false)).ConfigureAwait(false);
        }

        if (persist)
        {
            PersistConfig(host, domain: null, port, slug, project, envFile, healthEnabled, healthPath, containerPort, env);
        }
        Console.WriteLine($"Deployed. The app is live at http://{HostName(host)}:{port}", ConsoleStyle.Success);
        return 0;
    }

    // The one container port mode runs, on the published port.
    private async Task<int> StartPortContainerAsync(
        string host, string slug, int port, int containerPort, IReadOnlyList<string> env, string tag, CancellationToken cancellationToken)
    {
        var release = await ReleaseForAsync(host, slug, tag, env, cancellationToken).ConfigureAwait(false);
        var runtimeEnv = WriteEnvFile(slug, env);
        try
        {
            return await Run(BuildRunArguments(host, slug, domain: null, color: null, port, env, containerPort, tag, runtimeEnv, stopTimeout: ShutdownBudget.PortModeStopTimeout, release: release), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // The values are inside the container now; the local copy has no reason to outlive the call.
            if (runtimeEnv is not null)
            {
                _fileSystem.TryDelete(runtimeEnv);
            }
        }
    }

    /// <summary>
    ///     Port mode's automatic rollback: bring back what served before a start that did not come up healthy —
    ///     <c>:previous</c> after a deploy of <c>:current</c>, and <c>:current</c> after <c>rask deploy rollback</c>'s
    ///     start of <c>:previous</c>, which had stopped it. Always returns a non-zero exit code — the deploy (or the
    ///     rollback) failed either way; the only question is whether the box is left serving something.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Guarded by <paramref name="fallBack" />: the re-entry passes <c>false</c>, so it cannot recurse.
    ///         That flag is the whole recursion guard — there is no depth counter to get wrong.
    ///     </para>
    ///     <para>
    ///         Tags are deliberately left alone, unlike <c>rask deploy rollback</c>, which swaps them.
    ///         Nothing about the *configuration* succeeded here: the operator fixes the image and deploys
    ///         again, which overwrites <c>:current</c>. Swapping would file the last known-good image away
    ///         as <c>:previous</c> and let the next deploy lose it.
    ///     </para>
    /// </remarks>
    private async Task<int> RestorePreviousAsync(
        string host, string slug, int port, int containerPort, IReadOnlyList<string> env,
        bool healthEnabled, string healthPath, string tag, bool fallBack, string reason,
        CancellationToken cancellationToken)
    {
        if (!fallBack)
        {
            // Already the restore attempt. Report plainly rather than trying again.
            Console.WriteErrorLine($"{reason} The version that served before did not come up either.", ConsoleStyle.Error);
            return 1;
        }

        // A rollback stopped :current to start :previous; :current is what served, and is what comes back.
        if (!string.Equals(tag, CurrentTag, StringComparison.Ordinal))
        {
            Console.WriteErrorLine(reason, ConsoleStyle.Error);
            WriteHeading($"Restoring {slug}:{CurrentTag}…");
            var back = await DeployPortAsync(
                host, slug, port, containerPort, env, project: null, envFile: null, healthEnabled, healthPath,
                cancellationToken, tag: CurrentTag, persist: false, fallBack: false).ConfigureAwait(false);
            if (back == 0)
            {
                Console.WriteLine(
                    $"The version that was serving is back on port {port}. The rollback itself failed — {slug}:{PreviousTag} did not come up.",
                    ConsoleStyle.Warning);
            }

            return 1;
        }

        var lookup = await ResolveRollbackImageAsync(host, slug, cancellationToken).ConfigureAwait(false);
        if (lookup.Failure is { } failure)
        {
            Console.WriteErrorLine(reason, ConsoleStyle.Error);
            return Unread(host, $"{slug}:{PreviousTag}, so nothing was restored,", failure);
        }

        if (lookup.Image is null)
        {
            Console.WriteErrorLine($"{reason} There is no previous image to fall back to.", ConsoleStyle.Error);
            await Console.Error.WriteLineAsync("This is the app's first deploy, so there is no earlier version to go back to. Fix the problem above and deploy again.", cancellationToken).ConfigureAwait(false);
            return 1;
        }

        Console.WriteErrorLine(reason, ConsoleStyle.Error);
        WriteHeading($"Restoring {slug}:{PreviousTag}…");

        var restored = await DeployPortAsync(
            host, slug, port, containerPort, env, project: null, envFile: null, healthEnabled, healthPath,
            cancellationToken, tag: PreviousTag, persist: false, fallBack: false).ConfigureAwait(false);

        if (restored == 0)
        {
            Console.WriteLine(
                $"The previous version is serving again on port {port}. The deploy itself failed — fix the image and deploy again.",
                ConsoleStyle.Warning);
        }

        return 1;
    }

    // ── The domain path: blue-green swap behind a shared, multi-app Caddy proxy (zero downtime). ────────
    private async Task<int> DeployWithProxyAsync(
        string host, string slug, string domain, int containerPort, IReadOnlyList<string> env, string? project, string? envFile, bool healthEnabled, string healthPath, CancellationToken cancellationToken, string tag = CurrentTag, bool persist = true,
        string redirects = "", DnsProvider? dns = null, string? dnsEnvFile = null)
    {
        // The live containers are the source of truth. Read here for the current color of this app (to pick the
        // next) and the pre-checks; the switch reads them again under the lock, since this listing is stale by then.
        // The four reads the pre-checks need don't depend on each other, so they are asked together, not in turn.
        await Console.Out.WriteLineAsync($"Reading what runs on {HostName(host)}…", cancellationToken).ConfigureAwait(false);
        var listing = ListAppsAsync(host, cancellationToken);
        var files = ReadAppFilesAsync(host, cancellationToken);
        var proxyLabel = Capture(BuildCaddyDnsLabelArguments(host), cancellationToken);
        var network = NetworkExistsAsync(host, cancellationToken);
        await Task.WhenAll(listing, files, proxyLabel, network).ConfigureAwait(false);

        if (await listing.ConfigureAwait(false) is not { } apps
            || await NameIsTakenAsync(host, slug, domain, redirects, apps, await files.ConfigureAwait(false)).ConfigureAwait(false))
        {
            return 1;
        }

        // Which proxy this deploy needs — decided before anything starts, so a wildcard nobody can prove fails here
        // rather than after the new container is up.
        var proxy = await PlanProxyAsync(slug, domain, redirects, apps, await proxyLabel.ConfigureAwait(false), dns, dnsEnvFile).ConfigureAwait(false);
        var current = apps.FirstOrDefault(a => string.Equals(a.App, slug, StringComparison.Ordinal)).Color;
        var newColor = NextColor(string.IsNullOrEmpty(current) ? null : current);
        var newContainer = $"{slug}-{newColor}";

        // Then the network, and the running colour's uninterruptible work waited out before anything of it is stopped or switched.
        if (proxy is null
            || !await EnsureNetworkAsync(host, slug, await network.ConfigureAwait(false), cancellationToken).ConfigureAwait(false)
            || !await WaitOutColourWorkAsync(host, slug, domain, env, tag, current, cancellationToken).ConfigureAwait(false))
        {
            return 1;
        }

        if (await StopForExclusiveAsync(host, slug, domain, env, tag, current, newContainer, cancellationToken).ConfigureAwait(false) is not { } exclusive)
        {
            return 1;
        }

        if (!await StartAndGateAsync(host, slug, domain, newColor, containerPort, env, tag, healthEnabled, healthPath, redirects, cancellationToken).ConfigureAwait(false))
        {
            return exclusive.Count > 0 ? await StayDown(slug, exclusive, reason: null).ConfigureAwait(false) : 1;
        }

        var change = new ProxySwitch(host, slug, domain, new RouteTarget(newContainer, containerPort, redirects), proxy.Value, healthEnabled, healthPath);
        if (!await RouteNewColorAsync(change, cancellationToken).ConfigureAwait(false))
        {
            return 1;
        }

        if (persist)
        {
            PersistConfig(host, domain, port: null, slug, project, envFile, healthEnabled, healthPath, containerPort, env, redirects);
        }
        ReportDeployed(host, domain, redirects);

        // Traffic is already on the new colour. The old one finishes its running jobs, outside the box's lock — other
        // apps' deploys never wait out this app's drain — but under this app's, so its next deploy does.
        await RetireOldColorsAsync(host, slug, newContainer, cancellationToken).ConfigureAwait(false);
        return 0;
    }

    /// <summary>The "Deployed" line — said the moment traffic is on the new colour, before the old one drains.</summary>
    private void ReportDeployed(string host, string domain, string redirects)
    {
        var hosts = SiteDomains.Hosts(domain);
        Console.WriteLine($"Deployed. The app is live at {string.Join(", ", hosts.Select(h => $"https://{h}"))}", ConsoleStyle.Success);
        if (redirects.Length > 0)
        {
            Console.WriteLine($"  {SiteDomains.CaddyAddress(redirects)} redirect{(SiteDomains.Hosts(redirects).Count > 1 ? "" : "s")} to https://{SiteDomains.Primary(domain)}", ConsoleStyle.Dim);
        }

        var named = hosts.Concat(SiteDomains.Hosts(redirects)).ToList();
        Console.WriteLine($"  (make sure the DNS A/AAAA record{(named.Count > 1 ? "s" : "")} of {string.Join(", ", named)} point{(named.Count > 1 ? "" : "s")} at {HostName(host)})", ConsoleStyle.Dim);
    }

    /// <summary>
    /// Whether a name this app asks for belongs to another app (said which, and what to do). A name another app's
    /// container answers on, or one another app's file in the proxy still names — a stopped app's file stays, so its
    /// names stay taken until it is removed. Caddy refuses one host in two site blocks, and would only say so at the
    /// reload, after the new container had started; asked first, the deploy stops before anything moves.
    /// </summary>
    private async Task<bool> NameIsTakenAsync(
        string host, string slug, string domain, string redirects, IReadOnlyList<DeployedApp> apps, IReadOnlyDictionary<string, string> appFiles)
    {
        if (FindTakenHost(apps, slug, domain, redirects) is { } taken)
        {
            Console.WriteErrorLine($"{taken.Host} is already {(taken.Redirected ? "redirected" : "served")} by the app '{taken.App}' on this box — one name can belong to only one app.", ConsoleStyle.Error);
            await Console.Error.WriteLineAsync($"Deploy '{taken.App}' without it first, or leave it out of this app's --domain/--redirect.").ConfigureAwait(false);
            return true;
        }

        if (CaddySites.FindHostInFiles(appFiles, slug, domain, redirects) is not { } named)
        {
            return false;
        }

        var file = CaddySites.FragmentPath(named.App);
        Console.WriteErrorLine($"{named.Host} is named by the proxy's file for the app '{named.App}' ({file}) — one name can belong to only one app.", ConsoleStyle.Error);
        await Console.Error.WriteLineAsync($"If '{named.App}' is gone for good, remove its file: docker -H ssh://{host} exec {CaddyContainer} rm {file}").ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// The shared proxy a deploy needs: whether it must be (re)created with a DNS provider's image, and which provider
    /// proves the wildcard certificates — or <c>null</c> when the deploy can't go ahead (said why).
    ///
    /// <para>A proxy already labelled with a provider is kept as it is, whoever deploys and whatever they pass — CI has
    /// no credentials, and must neither downgrade it to the stock image nor recreate it. A provider is put on only when
    /// <c>--dns</c> asks for one the proxy hasn't got, and that needs the credentials to start it with.</para>
    /// </summary>
    private async Task<ProxyPlan?> PlanProxyAsync(
        string slug, string domain, string redirects, IReadOnlyList<DeployedApp> apps, ProcessResult inspected, DnsProvider? requested, string? dnsEnvFile)
    {
        var running = inspected.ExitCode == 0 ? DnsProvider.Named(inspected.StandardOutput.Trim()) : null;

        if (running is not null && requested is not null && !ReferenceEquals(running, requested))
        {
            Console.WriteErrorLine($"The proxy on this box proves certificates with '{running.Name}', not '{requested.Name}' — one provider per box.", ConsoleStyle.Error);
            return null;
        }

        var provider = running ?? requested;
        var routes = BuildRoutingMap(apps, slug, domain, new RouteTarget(string.Empty, 0, redirects));
        if (provider is null && NeedsDnsChallenge(routes))
        {
            Console.WriteErrorLine("A '*.' host needs its certificate proven over DNS (Let's Encrypt issues wildcards only by DNS-01), and the proxy on this box has no DNS provider.", ConsoleStyle.Error);
            await Console.Error.WriteLineAsync($"Deploy once with --dns azure --dns-env-file <file setting {string.Join(", ", DnsProvider.Azure.Variables)}> — the proxy keeps the provider from then on.").ConfigureAwait(false);
            return null;
        }

        var recreate = requested is not null && running is null;
        if (recreate && dnsEnvFile is null)
        {
            Console.WriteErrorLine($"Putting the '{requested!.Name}' DNS provider on the proxy needs its credentials: --dns-env-file <file setting {string.Join(", ", requested.Variables)}>.", ConsoleStyle.Error);
            return null;
        }

        return new ProxyPlan(provider, recreate ? dnsEnvFile : null);
    }

    /// <summary>
    /// What a deploy does to the shared proxy: <see cref="Provider"/> proves the wildcard certificates (or none does);
    /// <see cref="CreateWithCredentials"/> set means the proxy is (re)created with that provider's image and these
    /// credentials.
    /// </summary>
    private readonly record struct ProxyPlan(DnsProvider? Provider, string? CreateWithCredentials);

    /// <summary>
    /// Start the next colour and gate it. A step that stalls on the way takes the new colour back out (best effort) before
    /// the deploy stops, so the box is left as it was: the old colour serving, no half-started one beside it.
    /// </summary>
    private async Task<bool> StartAndGateAsync(
        string host, string slug, string domain, string newColor, int containerPort, IReadOnlyList<string> env, string tag, bool healthEnabled, string healthPath, string redirects, CancellationToken cancellationToken)
    {
        var newContainer = $"{slug}-{newColor}";
        try
        {
            return await StartColorAsync(host, slug, domain, newColor, containerPort, env, tag, cancellationToken, redirects).ConfigureAwait(false)
                && await GateColorAsync(host, newContainer, containerPort, env, healthEnabled, healthPath, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            try
            {
                await Run(BuildRemoveArguments(host, newContainer), cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // The box does not answer at all; the next deploy frees the name before it starts this colour.
            }

            throw;
        }
    }

    /// <summary>Starts the next color's container beside the live one.</summary>
    private async Task<bool> StartColorAsync(
        string host, string slug, string domain, string newColor, int containerPort, IReadOnlyList<string> env, string tag, CancellationToken cancellationToken, string redirects = "")
    {
        var newContainer = $"{slug}-{newColor}";

        // Free the target-color name first: a prior deploy that failed after starting the new color (e.g. a
        // failed reload) can leave it behind, and `docker run --name` would otherwise collide.
        await Run(BuildRemoveArguments(host, newContainer), cancellationToken).ConfigureAwait(false); // ignore-absent

        await Console.Out.WriteLineAsync($"Starting {newContainer} ({SiteDomains.Describe(domain)})…", cancellationToken).ConfigureAwait(false);
        // In domain mode the app is reached internally on its container port; no host port is published.
        var release = await ReleaseForAsync(host, slug, tag, env, cancellationToken).ConfigureAwait(false);
        var runtimeEnv = WriteEnvFile(slug, env);
        int started;
        try
        {
            started = await Run(BuildRunArguments(host, slug, domain, newColor, containerPort, env, containerPort, tag, runtimeEnv, redirects, StopBudget, release), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (runtimeEnv is not null)
            {
                _fileSystem.TryDelete(runtimeEnv);
            }
        }

        if (started != 0)
        {
            Console.WriteErrorLine("Failed to start the new container.", ConsoleStyle.Error);
            return false;
        }

        return true;
    }

    /// <summary>Whether the new color came up and answers; when it didn't, it is removed and the old one keeps serving.</summary>
    private async Task<bool> GateColorAsync(
        string host, string newContainer, int containerPort, IReadOnlyList<string> env, bool healthEnabled, string healthPath, CancellationToken cancellationToken)
    {
        // Gate before switching traffic: a container that never came up must not take the domain, and the
        // old one keeps serving (safe rollback — this deploy simply didn't happen).
        if (!await WaitUntilRunningAsync(host, newContainer, cancellationToken).ConfigureAwait(false))
        {
            await DumpLogsAsync(host, newContainer, env, cancellationToken).ConfigureAwait(false);
            await Run(BuildRemoveArguments(host, newContainer), cancellationToken).ConfigureAwait(false);
            Console.WriteErrorLine("The new container exited before it was ready — left the previous version serving.", ConsoleStyle.Error);
            return false;
        }

        // Second gate: the container is up, but is the app actually answering? Probe over HTTP before
        // touching the proxy, so a container that starts but 500s (bad config, failed migration) never
        // takes the domain — remove it and leave the old color serving (safe rollback).
        if (healthEnabled && !await WaitUntilHealthyAsync(host, newContainer, healthPath, containerPort, cancellationToken).ConfigureAwait(false))
        {
            await DumpLogsAsync(host, newContainer, env, cancellationToken).ConfigureAwait(false);
            await Run(BuildRemoveArguments(host, newContainer), cancellationToken).ConfigureAwait(false);
            await Console.Error.WriteLineAsync(HealthFailureMessage(healthPath, rolledBack: true), cancellationToken).ConfigureAwait(false);
            return false;
        }

        return true;
    }

    private async Task<bool> WaitUntilRunningAsync(string host, string container, CancellationToken cancellationToken)
    {
        // The poll is otherwise silent until it ends — show a status so an interactive user sees it's working (a no-op
        // when stdout is redirected/piped). Asked at once: a container that's already up costs one inspect.
        return await Activity.RunAsync(Console, $"Waiting for {container} to become healthy…", () => Readiness.UntilAsync(async () =>
        {
            var result = await Capture(BuildInspectRunningArguments(host, container), cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0 && result.StandardOutput.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
        }, cancellationToken)).ConfigureAwait(false);
    }

    // Probe the app over HTTP from an ephemeral curl container sharing the target's network namespace, so
    // it works whether or not a host port is published (domain mode publishes none) and needs no HTTP client
    // in the app image. Asked at once, then every ReadinessDelay until ReadinessTimeout — the app may warm up
    // after the container is up, and the deploy moves on the moment it answers.
    private async Task<bool> WaitUntilHealthyAsync(string host, string container, string healthPath, int containerPort, CancellationToken cancellationToken)
    {
        await Console.Out.WriteLineAsync($"Checking that {container} answers {healthPath}…", cancellationToken).ConfigureAwait(false);
        var started = Clock.GetTimestamp();
        var healthy = await Readiness.UntilAsync(
            async () => await Run(BuildHealthCheckArguments(host, container, healthPath, containerPort), cancellationToken).ConfigureAwait(false) == 0,
            cancellationToken).ConfigureAwait(false);
        if (healthy)
        {
            Console.WriteLine($"  {container} answered {healthPath} after {StopTimeout.Format(TimeSpan.FromSeconds((int)Clock.GetElapsedTime(started).TotalSeconds))}.", ConsoleStyle.Dim);
        }

        return healthy;
    }

    // Run a command until it exits zero, across the readiness window. Used for the Caddy reload, whose admin
    // endpoint may not be up yet the first time on a freshly-started proxy.
    private async Task<int> RunWithRetryAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var exit = 0;
        await Readiness.UntilAsync(
            async () =>
            {
                exit = await Run(args, cancellationToken).ConfigureAwait(false);
                return exit == 0;
            },
            cancellationToken).ConfigureAwait(false);
        return exit;
    }

    /// <summary>
    /// Show the failing container's last log lines, with any value we passed in via <c>--env</c> /
    /// <c>--env-file</c> masked out first. An app that logs its own configuration on a failed start is
    /// ordinary, and this output goes to stderr — which, in the workflow <c>--github-actions</c> writes,
    /// is a CI job log. We can't know what else is a secret, but we do know exactly what we handed it.
    /// </summary>
    private async Task DumpLogsAsync(string host, string container, IReadOnlyList<string> env, CancellationToken cancellationToken)
    {
        var logs = await Capture(BuildLogsArguments(host, container), cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(logs.StandardOutput))
        {
            await Console.Error.WriteLineAsync(MaskSecrets(logs.StandardOutput.TrimEnd(), env), cancellationToken).ConfigureAwait(false);
        }

        if (!string.IsNullOrWhiteSpace(logs.StandardError))
        {
            await Console.Error.WriteLineAsync(MaskSecrets(logs.StandardError.TrimEnd(), env), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Write the runtime environment to a local file for <c>--env-file</c>, or return null when there is
    /// nothing it can carry. The file is this machine's, not the host's: the docker CLI reads it here and
    /// sends the values over the API, which is the point — they never reach an argv anyone can read.
    /// </summary>
    private string? WriteEnvFile(string slug, IReadOnlyList<string> env)
    {
        var carriable = env.Where(CanGoInEnvFile).ToArray();
        if (carriable.Length == 0)
        {
            return null;
        }

        // Owner-only: it holds the app's secrets, and the temp dir is shared with every other user of the machine.
        var path = Path.Combine(Path.GetTempPath(), $"rask-{slug}-{Guid.NewGuid():N}.env");
        _fileSystem.WriteSecretText(path, string.Join('\n', carriable) + "\n");
        return path;
    }

    private Task<int> Run(IReadOnlyList<string> args, CancellationToken cancellationToken) =>
        _process.RunAsync("docker", args, _workingDirectory, cancellationToken);

    private Task<ProcessResult> Capture(IReadOnlyList<string> args, CancellationToken cancellationToken) =>
        _process.CaptureAsync("docker", args, _workingDirectory, cancellationToken);

    private static string HealthFailureMessage(string healthPath, bool rolledBack) =>
        $"The new container is running but failed its HTTP health check at {healthPath}"
        + (rolledBack ? " — left the previous version serving." : ".")
        + " Fix the app, or deploy with --no-health-check (or --health-path <path> if readiness is served elsewhere).";
}
