using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.E2E.Tests;

/// <summary>
/// The deploy gate: run the real <c>rask deploy</c> against a container standing in for a bare VPS and
/// assert on what actually happened <b>on the host</b> — an image that built, a container that answers
/// HTTP, a Caddyfile a real Caddy accepted, a volume whose contents outlived the container.
///
/// <para>These are the assertions the mocked suite structurally cannot make. <see cref="DeployCommandTests"/>
/// proves <c>docker run</c> is spelled correctly; this proves the thing it spells actually serves.</para>
/// </summary>
public sealed class DeployHostE2ETests(DeployHostFixture host) : IClassFixture<DeployHostFixture>
{
    /// <summary>
    /// The app under deployment. Deliberately tiny (busybox httpd, no .NET) so the gate measures the deploy
    /// path rather than a SDK image pull: the mechanics being tested — build here and ship to the box, health-gate, swap,
    /// mount the volume — are identical whatever the image contains. Each boot appends to a file under
    /// <c>/data</c>, which is how volume persistence is observed across container replacement.
    /// </summary>
    private const string AppDockerfile = """
        FROM docker.io/library/nginx:alpine
        RUN mkdir -p /data \
         && printf 'server { listen 8080; location /health { return 200 "ok"; } }\n' > /etc/nginx/conf.d/default.conf
        EXPOSE 8080
        CMD ["/bin/sh","-c","echo boot >> /data/boots.txt; exec nginx -g 'daemon off;'"]
        """;

    [Fact]
    public async Task Deploy_to_a_port_builds_runs_and_answers_its_health_check()
    {
        var project = Start(out var console, out var command);

        var exit = await command.ExecuteAsync(["--host", host.Host, "--port", "8080", "--app", "portapp"], CancellationToken.None);

        Assert.True(exit == 0, $"deploy failed.\n{console.OutText}\n{console.ErrorText}");
        Assert.Contains("Deployed.", console.OutText, StringComparison.Ordinal);

        // The container is genuinely up on the host, and the app answers on the published port.
        var (_, running) = await host.DockerAsync("ps", "--filter", "name=portapp", "--format", "{{.Names}} {{.Status}}");
        Assert.Contains("portapp", running, StringComparison.Ordinal);
        Assert.Contains("Up", running, StringComparison.Ordinal);

        var (probeExit, body) = await host.OnHostAsync("wget -qO- http://127.0.0.1:8080/health");
        Assert.True(probeExit == 0, $"the deployed app didn't answer on the published port: {body}");
        Assert.Contains("ok", body, StringComparison.Ordinal);

        // The host is the source of truth for the next deploy, so the config it remembers must be real.
        Assert.True(File.Exists(Path.Combine(project, ".rask", "deploy.json")), "deploy.json wasn't persisted.");
    }

    /// <summary>
    /// The image is built here and streamed to the box (<c>docker save | gzip | docker load</c>): the box ends up with
    /// <c>:current</c> and <c>:latest</c> naming the loaded image, labelled with the release the container is told, and
    /// this machine keeps no copy. Only a real pair of daemons can prove the stream loads.
    /// </summary>
    [Fact]
    public async Task The_image_is_built_here_shipped_to_the_box_and_named_as_a_release()
    {
        Start(out var console, out var command);

        var exit = await command.ExecuteAsync(["--host", host.Host, "--port", "8097", "--app", "shipapp"], CancellationToken.None);

        Assert.True(exit == 0, $"deploy failed.\n{console.OutText}\n{console.ErrorText}");
        Assert.Contains("Building shipapp:current here for linux/", console.OutText, StringComparison.Ordinal);
        Assert.Contains("Sending shipapp:current to", console.OutText, StringComparison.Ordinal);
        var (_, label) = await host.DockerAsync("image", "inspect", "--format", "{{index .Config.Labels \"rask.release\"}}", "shipapp:latest");
        Assert.Matches(@"^v\d{2}\.\d{2}\.\d{2}\.\d{2}\.\d{2}\.\d{2}$", label.Trim());
        var (_, version) = await host.DockerAsync("exec", "shipapp", "printenv", "Rask__Version");
        Assert.Equal(label.Trim(), version.Trim());
        var (here, _) = await DeployE2E.RunAsync("docker", ["image", "inspect", "shipapp:current"], cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotEqual(0, here); // the copy built here was removed once the box had it
    }

    /// <summary>
    /// The database-survives-redeploy contract. Every deploy runs a <em>fresh container</em>, so the SQLite
    /// file only survives because <c>rask deploy</c> mounts a per-app named volume at <c>/data</c> — the
    /// single most destructive thing to get wrong, and previously asserted only against a mock.
    /// </summary>
    [Fact]
    public async Task Redeploy_keeps_the_data_volume()
    {
        var project = Start(out var console, out var command);
        string[] args = ["--host", host.Host, "--port", "8081", "--app", "dataapp"];

        Assert.True(await command.ExecuteAsync(args, CancellationToken.None) == 0, $"first deploy failed.\n{console.ErrorText}");
        var (_, first) = await host.DockerAsync("exec", "dataapp", "cat", "/data/boots.txt");
        Assert.Equal(1, CountBoots(first));

        // A second deploy replaces the container entirely — same volume, so the file must accumulate.
        Assert.True(await command.ExecuteAsync(args, CancellationToken.None) == 0, $"redeploy failed.\n{console.ErrorText}");
        var (_, second) = await host.DockerAsync("exec", "dataapp", "cat", "/data/boots.txt");
        Assert.Equal(2, CountBoots(second));

        Assert.True(File.Exists(Path.Combine(project, ".rask", "deploy.json")));
    }

    /// <summary>
    ///     <c>rask db backup --remote</c> then <c>rask db restore --remote</c>, against a real deployed app:
    ///     write rows, back up, change them, restore, and assert the original rows came back.
    /// </summary>
    /// <remarks>
    ///     This is the case that cannot be mocked. It needs a real Docker host to prove the throwaway
    ///     container can reach the named volume, that <c>docker cp</c> can address a created-but-never-started
    ///     helper, that the app really is stopped and restarted around the swap, and that the file that comes
    ///     back is a readable SQLite database rather than a torn one. A unit test can only pin the argv.
    /// </remarks>
    [Fact]
    public async Task Backup_and_restore_round_trip_against_the_deployed_volume()
    {
        var project = Start(out var console, out var deploy);
        string[] deployArgs = ["--host", host.Host, "--port", "8083", "--app", "backupapp"];
        Assert.True(await deploy.ExecuteAsync(deployArgs, CancellationToken.None) == 0, $"deploy failed.\n{console.ErrorText}");

        // A real SQLite database in the app's volume, with a row worth losing.
        await SqlAsync("CREATE TABLE t(v TEXT NOT NULL); INSERT INTO t VALUES('original');");
        Assert.Equal("original", await SqlAsync("SELECT v FROM t;"));

        var db = new DbCommand(console, new SystemFileSystem(), new EnvScopedProcessRunner(host.Environment, host.Executables), project);
        var backup = Path.Combine(project, "backup.db");

        Assert.True(
            await db.ExecuteAsync(["backup", "--remote", "--host", host.Host, "--app", "backupapp", "--output", backup], CancellationToken.None) == 0,
            $"backup failed.\n{console.ErrorText}");
        Assert.True(File.Exists(backup), "the backup never arrived locally");
        Assert.True(new FileInfo(backup).Length > 0, "the backup is empty");

        // Diverge, so a restore that silently did nothing would still fail the assertion below.
        await SqlAsync("UPDATE t SET v='changed';");
        Assert.Equal("changed", await SqlAsync("SELECT v FROM t;"));

        Assert.True(
            await db.ExecuteAsync(["restore", backup, "--remote", "--host", host.Host, "--app", "backupapp", "--yes"], CancellationToken.None) == 0,
            $"restore failed.\n{console.ErrorText}");

        Assert.Equal("original", await SqlAsync("SELECT v FROM t;"));

        // The app was brought back up, not left stopped — a restore that ends in an outage is a failure.
        var (_, running) = await host.DockerAsync("inspect", "--format", "{{.State.Running}}", "backupapp");
        Assert.Contains("true", running, StringComparison.Ordinal);
    }

    // Run one statement against the deployed app's database, the same way the backup does: a throwaway
    // container mounted on the named volume.
    private async Task<string> SqlAsync(string sql)
    {
        var (exit, output) = await host.DockerAsync(
            "run", "--rm", "-v", "backupapp-data:/data", "alpine:3.25",
            "sh", "-c", $"apk add --no-cache sqlite >/dev/null && sqlite3 /data/app.db \"{sql}\"");
        Assert.True(exit == 0, $"sqlite in the volume failed: {output}");
        return output.Trim();
    }

    /// <summary>
    /// The zero-downtime path: a blue-green swap behind the shared Caddy proxy. This is the one that needs a
    /// real host most — the Caddyfile is generated as text and only a running Caddy can say whether it is
    /// valid, and the colour bookkeeping is read back from live container labels.
    /// </summary>
    [Fact]
    public async Task Domain_deploy_swaps_colour_behind_a_real_caddy()
    {
        Start(out var console, out var command);
        string[] args = ["--host", host.Host, "--domain", "rask-e2e.test", "--app", "webapp"];

        Assert.True(await command.ExecuteAsync(args, CancellationToken.None) == 0, $"first domain deploy failed.\n{console.OutText}\n{console.ErrorText}");
        // Every step went over the one forwarded SSH connection, not a login per step.
        Assert.DoesNotContain("Could not keep one SSH connection open", console.OutText, StringComparison.Ordinal);

        var (_, afterFirst) = await host.DockerAsync("ps", "--format", "{{.Names}}");
        Assert.Contains("webapp-blue", afterFirst, StringComparison.Ordinal);
        Assert.Contains("rask-caddy", afterFirst, StringComparison.Ordinal);

        // A real Caddy accepted the generated Caddyfile — `caddy reload` validates before applying, so the
        // deploy returning 0 already means it parsed. Assert the route landed in the running config too.
        var (_, caddyfile) = await host.DockerAsync("exec", "rask-caddy", "cat", CaddySites.FragmentPath("webapp"));
        Assert.Contains("rask-e2e.test", caddyfile, StringComparison.Ordinal);
        Assert.Contains("webapp-blue:8080", caddyfile, StringComparison.Ordinal);

        Assert.True(await command.ExecuteAsync(args, CancellationToken.None) == 0, $"second domain deploy failed.\n{console.ErrorText}");

        // Green took over and blue was retired — the swap, observed on the host rather than in argv.
        var (_, afterSecond) = await host.DockerAsync("ps", "--format", "{{.Names}}");
        Assert.Contains("webapp-green", afterSecond, StringComparison.Ordinal);
        Assert.DoesNotContain("webapp-blue", afterSecond, StringComparison.Ordinal);

        var (_, reloaded) = await host.DockerAsync("exec", "rask-caddy", "cat", CaddySites.FragmentPath("webapp"));
        Assert.Contains("webapp-green:8080", reloaded, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two apps deployed at once, twice — the 2026-10-20 incident, where one deploy rewrote the shared Caddyfile from
    /// a listing taken before the other swapped colours and left it routed to a removed container. Each app now writes
    /// only its own file under the box's deploy lock, so both must end up served, through the real proxy, by their
    /// own new colour. The <c>.localhost</c> names get a certificate from Caddy's internal CA, so the request goes
    /// through TLS exactly as a visitor's does.
    /// </summary>
    [Fact]
    public async Task Two_apps_deployed_at_once_are_each_served_by_their_own_new_colour()
    {
        var oneProject = Start(out var oneConsole, out var one);
        var twoProject = Start(out var twoConsole, out var two);
        File.WriteAllText(Path.Combine(oneProject, "Dockerfile"), AppWithMarker("APP-ONE $hostname"));
        File.WriteAllText(Path.Combine(twoProject, "Dockerfile"), AppWithMarker("APP-TWO $hostname"));
        string[] oneArgs = ["--host", host.Host, "--domain", "one.rask-e2e.localhost", "--app", "concurrent-one"];
        string[] twoArgs = ["--host", host.Host, "--domain", "two.rask-e2e.localhost", "--app", "concurrent-two"];

        var first = await Task.WhenAll(one.ExecuteAsync(oneArgs, CancellationToken.None), two.ExecuteAsync(twoArgs, CancellationToken.None));
        var second = await Task.WhenAll(one.ExecuteAsync(oneArgs, CancellationToken.None), two.ExecuteAsync(twoArgs, CancellationToken.None));

        var log = $"\n--- one ---\n{oneConsole.OutText}\n{oneConsole.ErrorText}\n--- two ---\n{twoConsole.OutText}\n{twoConsole.ErrorText}";
        Assert.True(first.All(exit => exit == 0) && second.All(exit => exit == 0), $"a concurrent deploy failed.{log}");
        // Both images were built here and shipped, not built on the box — the box only loaded them.
        Assert.Contains("Sending concurrent-one:current to", oneConsole.OutText, StringComparison.Ordinal);
        Assert.Contains("Sending concurrent-two:current to", twoConsole.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("on the box instead", log, StringComparison.Ordinal);
        Assert.DoesNotContain("building on", log, StringComparison.Ordinal);
        var (_, containers) = await host.DockerAsync("ps", "--format", "{{.Names}}");
        Assert.DoesNotContain("concurrent-one-blue", containers, StringComparison.Ordinal);
        Assert.DoesNotContain("concurrent-two-blue", containers, StringComparison.Ordinal);
        Assert.Equal($"APP-ONE {await HostnameOfAsync("concurrent-one-green")}", await ThroughProxyAsync("one.rask-e2e.localhost"));
        Assert.Equal($"APP-TWO {await HostnameOfAsync("concurrent-two-green")}", await ThroughProxyAsync("two.rask-e2e.localhost"));
        var (_, config) = await host.DockerAsync("exec", "rask-caddy", "curl", "-fsS", "http://localhost:2019/config/");
        Assert.Equal(["concurrent-one-green:8080"], CaddyRouteCheck.Upstreams(config, "one.rask-e2e.localhost"));
        Assert.Equal(["concurrent-two-green:8080"], CaddyRouteCheck.Upstreams(config, "two.rask-e2e.localhost"));
    }

    /// <summary>
    /// An app's deploy lock lives while its holder renews it and frees itself once the holder stops — the lease script
    /// runs in the proxy image's own busybox, which only a real container can prove.
    /// </summary>
    [Fact]
    public async Task An_app_lock_lives_while_renewed_and_frees_itself_once_it_is_not()
    {
        Start(out _, out _);
        var take = ProxyCommands.BuildAppLockArguments(host.Host, "leasecheck", "e2e", leaseSeconds: 4);

        var (taken, output) = await host.DockerAsync([.. take.Skip(2)]);
        Assert.True(taken == 0, $"the lock was not taken: {output}");
        // The id is the line of 64 hex digits: on a box without caddy:2 yet, docker's pull progress is in the merged output too.
        var id = output.Split('\n').Select(line => line.Trim()).Single(line => line.Length == 64 && line.All(char.IsAsciiHexDigitLower));
        for (var beat = 0; beat < 4; beat++)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            var (renewal, said) = await host.DockerAsync([.. ProxyCommands.BuildLockHeartbeatArguments(host.Host, id).Skip(2)]);
            Assert.True(renewal == 0, $"renewing the lock failed: {said}");
        }

        var (_, renewed) = await host.DockerAsync("ps", "--format", "{{.Names}}");
        await Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var (_, lapsed) = await host.DockerAsync("ps", "-a", "--format", "{{.Names}}");

        Assert.Contains("rask-deploy-lock-leasecheck", renewed, StringComparison.Ordinal); // 8 s on a 4 s lease
        Assert.DoesNotContain("rask-deploy-lock-leasecheck", lapsed, StringComparison.Ordinal);
    }

    /// <summary>A request to <paramref name="site"/> through the proxy, by its name over TLS, as a visitor's arrives.</summary>
    private async Task<string> ThroughProxyAsync(string site)
    {
        var (exit, body) = await host.DockerAsync("exec", "rask-caddy", "curl", "-fsSk", "--resolve", $"{site}:443:127.0.0.1", $"https://{site}/health");
        Assert.True(exit == 0, $"{site} did not answer through the proxy: {body}");
        return body.Trim();
    }

    /// <summary>The host name nginx reports for a container — its id, which tells one colour from another.</summary>
    private async Task<string> HostnameOfAsync(string container)
    {
        var (_, hostname) = await host.DockerAsync("inspect", "--format", "{{.Config.Hostname}}", container);
        return hostname.Trim();
    }

    /// <summary>
    /// A container that starts but never answers must not take the domain. The old version keeps serving and
    /// the failed colour is removed — the rollback that only exists at deploy time, proven end to end.
    /// </summary>
    [Fact]
    public async Task A_failing_health_check_leaves_the_previous_version_serving()
    {
        var project = Start(out var console, out var command);
        string[] good = ["--host", host.Host, "--domain", "rask-health.test", "--app", "healthapp"];
        Assert.True(await command.ExecuteAsync(good, CancellationToken.None) == 0, $"baseline deploy failed.\n{console.ErrorText}");

        // Replace the app with one that runs but serves nothing, then redeploy: the probe must fail.
        File.WriteAllText(
            Path.Combine(project, "Dockerfile"),
            """
            FROM docker.io/library/alpine:3.25
            EXPOSE 8080
            CMD ["sleep", "600"]
            """);

        var exit = await command.ExecuteAsync(good, CancellationToken.None);

        Assert.True(exit != 0, "a deploy whose health probe never passes must fail.");
        var (_, containers) = await host.DockerAsync("ps", "--format", "{{.Names}}");
        Assert.Contains("healthapp-blue", containers, StringComparison.Ordinal);   // the good one still serves
        Assert.DoesNotContain("healthapp-green", containers, StringComparison.Ordinal); // the bad one was removed

        var (_, caddyfile) = await host.DockerAsync("exec", "rask-caddy", "cat", CaddySites.FragmentPath("healthapp"));
        Assert.Contains("healthapp-blue:8080", caddyfile, StringComparison.Ordinal);
    }

    /// <summary>
    /// A build that stops printing — a download stalled inside it — is stopped at its idle deadline instead of holding
    /// the deploy and its lock open: the previous version keeps serving, and the app's lock is released.
    /// </summary>
    [Fact]
    public async Task A_build_that_goes_quiet_is_stopped_and_the_previous_version_keeps_serving()
    {
        var project = Start(out var console, out var command);
        string[] deploy = ["--host", host.Host, "--domain", "rask-stall.test", "--app", "stallapp"];
        Assert.True(await command.ExecuteAsync(deploy, CancellationToken.None) == 0, $"baseline deploy failed.\n{console.ErrorText}");
        File.WriteAllText(
            Path.Combine(project, "Dockerfile"),
            """
            FROM docker.io/library/alpine:3.25
            RUN sleep 600
            """);
        command.Deadlines = DeployDeadlines.Default with { BuildIdle = TimeSpan.FromSeconds(20), Progress = TimeSpan.FromSeconds(5) };

        var exit = await command.ExecuteAsync(deploy, CancellationToken.None);

        Assert.True(exit != 0, "a build that goes quiet must fail the deploy.");
        Assert.Contains("The build printed nothing for", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("still building", console.OutText, StringComparison.Ordinal);
        var (_, containers) = await host.DockerAsync("ps", "--format", "{{.Names}}");
        Assert.Contains("stallapp-blue", containers, StringComparison.Ordinal);
        Assert.DoesNotContain("stallapp-green", containers, StringComparison.Ordinal);
        Assert.DoesNotContain(ProxyCommands.AppLockContainer("stallapp"), containers, StringComparison.Ordinal);
    }

    /// <summary>
    /// An app that listens somewhere other than 8080 — the shape the standalone <c>wasm</c> template had
    /// (an nginx image on port 80) and which was undeployable, because the readiness probe and the proxy
    /// both aimed at a hardcoded 8080. Proven here against a real host: the probe has to actually connect.
    /// </summary>
    [Fact]
    public async Task An_app_on_a_non_default_container_port_deploys()
    {
        var project = Start(out var console, out var command);
        File.WriteAllText(
            Path.Combine(project, "Dockerfile"),
            """
            FROM docker.io/library/nginx:alpine
            RUN printf 'server { listen 3000; location /health { return 200 "ok"; } }\n' > /etc/nginx/conf.d/default.conf
            EXPOSE 3000
            CMD ["nginx", "-g", "daemon off;"]
            """.ReplaceLineEndings("\n"));

        var exit = await command.ExecuteAsync(
            ["--host", host.Host, "--domain", "rask-port.test", "--app", "portapp3000", "--container-port", "3000"],
            CancellationToken.None);

        Assert.True(exit == 0, $"deploy on a non-default container port failed.\n{console.OutText}\n{console.ErrorText}");

        // The proxy points at 3000, and the port was remembered as a label on the container itself so a
        // later deploy of a *different* app can carry its routes over without losing it.
        var (_, caddyfile) = await host.DockerAsync("exec", "rask-caddy", "cat", CaddySites.FragmentPath("portapp3000"));
        Assert.Contains("portapp3000-blue:3000", caddyfile, StringComparison.Ordinal);

        var (_, label) = await host.DockerAsync("inspect", "--format", "{{index .Config.Labels \"rask.port\"}}", "portapp3000-blue");
        Assert.Equal("3000", label.Trim());
    }

    /// <summary>
    /// The day-two verbs, against a real deployment. Rollback is the one that most needs a live host: it
    /// depends on image tags surviving a build that reuses them, which no mock can tell you.
    /// </summary>
    [Fact]
    public async Task Status_logs_and_rollback_operate_on_the_live_deployment()
    {
        var project = Start(out var console, out var command);
        string[] args = ["--host", host.Host, "--domain", "rask-ops.test", "--app", "opsapp"];

        // v1 — the version we will roll back to. A marker in the served body identifies it.
        File.WriteAllText(Path.Combine(project, "Dockerfile"), AppWithMarker("VERSION-ONE"));
        Assert.True(await command.ExecuteAsync(args, CancellationToken.None) == 0, $"v1 deploy failed.\n{console.ErrorText}");

        // v2 — starts and answers, so every deploy-time gate passes. It's simply the wrong build; that is
        // precisely the failure the blue-green rollback cannot help with, and what `rollback` is for.
        File.WriteAllText(Path.Combine(project, "Dockerfile"), AppWithMarker("VERSION-TWO"));
        Assert.True(await command.ExecuteAsync(args, CancellationToken.None) == 0, $"v2 deploy failed.\n{console.ErrorText}");
        Assert.Equal("VERSION-TWO", await ServedBodyAsync("opsapp"));

        var status = new StringConsole();
        var statusCommand = Command(project, status);
        Assert.Equal(0, await statusCommand.ExecuteAsync(["status", "--host", host.Host, "--app", "opsapp"], CancellationToken.None));
        Assert.Contains("opsapp", status.OutText, StringComparison.Ordinal);
        Assert.Contains("rask-ops.test", status.OutText, StringComparison.Ordinal);
        Assert.Contains("rollback", status.OutText, StringComparison.Ordinal); // ...and that one is possible

        var logs = new StringConsole();
        Assert.Equal(0, await Command(project, logs).ExecuteAsync(["logs", "--host", host.Host, "--app", "opsapp", "--tail", "10"], CancellationToken.None));

        var back = new StringConsole();
        var exit = await Command(project, back).ExecuteAsync(["rollback", "--host", host.Host, "--app", "opsapp"], CancellationToken.None);
        Assert.True(exit == 0, $"rollback failed.\n{back.OutText}\n{back.ErrorText}");

        // The proof: the live site serves v1 again, through the proxy, after a health-gated swap.
        Assert.Equal("VERSION-ONE", await ServedBodyAsync("opsapp"));

        // ...and rolling back again returns to v2, because the tags were swapped rather than consumed.
        var forward = new StringConsole();
        Assert.Equal(0, await Command(project, forward).ExecuteAsync(["rollback", "--host", host.Host, "--app", "opsapp"], CancellationToken.None));
        Assert.Equal("VERSION-TWO", await ServedBodyAsync("opsapp"));
    }

    /// <summary>
    /// Each deploy leaves the image two versions back untagged; the clean-up after a deploy removes it, and with a real
    /// daemon behind it proves what no mock can: <c>image prune</c> keeps every tagged image, so the rollback image
    /// survives three deploys and the rollback still serves it.
    /// </summary>
    [Fact]
    public async Task Three_deploys_leave_no_untagged_image_and_rollback_still_has_its_image()
    {
        var project = Start(out var console, out var command);
        string[] args = ["--host", host.Host, "--domain", "rask-prune.test", "--app", "pruneapp"];

        foreach (var version in new[] { "VERSION-ONE", "VERSION-TWO", "VERSION-THREE" })
        {
            File.WriteAllText(Path.Combine(project, "Dockerfile"), AppWithMarker(version));
            Assert.True(await command.ExecuteAsync(args, CancellationToken.None) == 0, $"{version} deploy failed.\n{console.OutText}\n{console.ErrorText}");
        }

        Assert.Contains("Cleaning up old images and build cache", console.OutText, StringComparison.Ordinal);
        Assert.Contains("Reclaimed ", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("Cleaning up failed", console.ErrorText, StringComparison.Ordinal);
        var (_, dangling) = await host.DockerAsync("images", "--filter", "dangling=true", "--format", "{{.ID}}");
        Assert.Equal(string.Empty, dangling.Trim());
        var (tagsExit, tags) = await host.DockerAsync("image", "inspect", "--format", "{{.Id}}", "pruneapp:current", "pruneapp:previous");
        Assert.True(tagsExit == 0, $"a tag the rollback needs is gone: {tags}");
        var back = new StringConsole();
        var exit = await Command(project, back).ExecuteAsync(["rollback", "--host", host.Host, "--app", "pruneapp"], CancellationToken.None);
        Assert.True(exit == 0, $"rollback failed.\n{back.OutText}\n{back.ErrorText}");
        Assert.Equal("VERSION-TWO", await ServedBodyAsync("pruneapp"));
    }

    [Fact]
    public async Task Rollback_refuses_when_there_is_no_previous_image()
    {
        var project = Start(out var console, out var command);
        Assert.True(
            await command.ExecuteAsync(["--host", host.Host, "--port", "8090", "--app", "onlyonce"], CancellationToken.None) == 0,
            $"first deploy failed.\n{console.ErrorText}");

        var back = new StringConsole();
        var exit = await Command(project, back).ExecuteAsync(["rollback", "--host", host.Host, "--app", "onlyonce"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("nothing to roll back to", back.ErrorText, StringComparison.Ordinal);
    }

    /// <summary>
    /// Secrets now reach the container through a file rather than the command line, and a redeploy that
    /// forgets one is refused. Both are worth proving against a real daemon: the first only works if
    /// docker actually applies <c>--env-file</c>, and the second has to survive a real round-trip through
    /// <c>.rask/deploy.json</c>.
    /// </summary>
    [Fact]
    public async Task Runtime_env_reaches_the_container_and_is_required_on_the_next_deploy()
    {
        var project = Start(out var console, out var command);
        string[] args = ["--host", host.Host, "--port", "8095", "--app", "envapp"];

        var exit = await command.ExecuteAsync([.. args, "--env", "DB_PASSWORD=hunter2"], CancellationToken.None);
        Assert.True(exit == 0, $"deploy with --env failed.\n{console.ErrorText}");

        // docker really did apply the env file: the value is live inside the container.
        var (_, value) = await host.DockerAsync("exec", "envapp", "printenv", "DB_PASSWORD");
        Assert.Equal("hunter2", value.Trim());

        // ...and the very next deploy, without it, is refused rather than starting the app unconfigured.
        var second = new StringConsole();
        var again = await Command(project, second).ExecuteAsync(args, CancellationToken.None);

        Assert.Equal(1, again);
        Assert.Contains("DB_PASSWORD", second.ErrorText, StringComparison.Ordinal);

        // The old container is untouched — a refusal changes nothing.
        var (_, still) = await host.DockerAsync("exec", "envapp", "printenv", "DB_PASSWORD");
        Assert.Equal("hunter2", still.Trim());
    }

    /// <summary>
    /// A deploy from GitHub Actions keeps its build cache in the runner's temp folder, and the next deploy, on a fresh
    /// runner, builds with it. The fresh runner is a fresh builder: removed between the two deploys, so what it finds
    /// came through the folder — a layer the first build made (the layer cache), and the file a <c>RUN --mount=type=cache</c>
    /// step wrote into its mount (carried out and back in), which no layer cache can carry. Only a real BuildKit proves both.
    /// </summary>
    [Fact]
    public async Task A_runner_deploy_builds_with_the_cache_the_previous_runner_kept()
    {
        var project = Start(out var console, out var command);
        var (buildx, _) = await DeployE2E.RunAsync("docker", ["buildx", "version"], cancellationToken: TestContext.Current.CancellationToken);
        // A docker CLI with no buildx FAILS this test (owner, 2026-12-21): a runner's build cache is what it proves, and a
        // skip would leave it unproven with every check green. Only a developer who says so, by name, skips it, outside CI.
        if (buildx != 0)
        {
            Assert.SkipWhen(!InCi && Environment.GetEnvironmentVariable(NoBuildx) == "1",
                $"{NoBuildx}=1: this docker CLI has no buildx, which a runner's build cache needs.");
            Assert.Fail($"This docker CLI has no buildx, which a runner's build cache needs: install the buildx plugin, or set "
                + $"{NoBuildx}=1 to skip this test outside CI.");
        }

        var temp = Path.Combine(project, "runner-temp");
        command.ReadEnvironment = name => name switch { "GITHUB_ACTIONS" => "true", "RUNNER_TEMP" => temp, _ => null };
        var mount = "rask-e2e-" + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllText(Path.Combine(project, "Dockerfile"), $$"""
            FROM docker.io/library/nginx:alpine
            RUN cat /proc/sys/kernel/random/uuid > /layer.txt
            COPY version.txt /version.txt
            RUN --mount=type=cache,id={{mount}},target=/cache \
                if [ ! -f /cache/seed.txt ]; then cat /proc/sys/kernel/random/uuid > /cache/seed.txt; fi; cp /cache/seed.txt /seed.txt
            RUN mkdir -p /data \
             && printf 'server { listen 8080; location /health { return 200 "ok"; } }\n' > /etc/nginx/conf.d/default.conf
            EXPOSE 8080
            CMD ["/bin/sh","-c","exec nginx -g 'daemon off;'"]
            """.ReplaceLineEndings("\n"));
        string[] args = ["--host", host.Host, "--port", "8099", "--app", "cacheapp"];

        var first = await DeployOnAFreshRunnerAsync(project, "one", command, console, args);
        var second = await DeployOnAFreshRunnerAsync(project, "two", Command(project, console, temp), console, args);

        Assert.Contains("Kept the build cache for the next deploy", console.OutText, StringComparison.Ordinal);
        Assert.Contains("Build cache: the last deploy's", console.OutText, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(temp, RunnerBuildCache.Root, "cacheapp", "mounts", mount)), console.OutText);
        Assert.True(first.Layer == second.Layer, $"the layer cache did not reach the fresh builder.\n{console.OutText}");
        Assert.True(first.Seed == second.Seed, $"the cache mount did not reach the fresh builder.\n{console.OutText}");
        Assert.Equal("two", second.Version);
    }

    /// <summary>One deploy from a runner with no builder yet, and what the image it put on the box was built with.</summary>
    private async Task<(string Layer, string Seed, string Version)> DeployOnAFreshRunnerAsync(string project, string version, DeployCommand command, StringConsole console, string[] args)
    {
        File.WriteAllText(Path.Combine(project, "version.txt"), version);
        await DeployE2E.RunAsync("docker", ["buildx", "rm", RunnerBuildCache.Builder], cancellationToken: TestContext.Current.CancellationToken);

        var exit = await command.ExecuteAsync(args, CancellationToken.None);

        Assert.True(exit == 0, $"deploy {version} failed.\n{console.OutText}\n{console.ErrorText}");
        var (_, built) = await host.DockerAsync("run", "--rm", "--entrypoint", "cat", "cacheapp:current", "/layer.txt", "/seed.txt", "/version.txt");
        var lines = built.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.True(lines.Length == 3, built);
        return (lines[0], lines[1], lines[2]);
    }

    /// <summary>An app whose body identifies which build is serving.</summary>
    // The named opt-out of the runner build-cache test, honoured outside CI only.
    private const string NoBuildx = "RASK_NO_DOCKER_BUILDX";

    private static bool InCi =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"))
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));

    private static string AppWithMarker(string marker) =>
        $$"""
        FROM docker.io/library/nginx:alpine
        RUN mkdir -p /data \
         && printf 'server { listen 8080; location /health { return 200 "{{marker}}"; } }\n' > /etc/nginx/conf.d/default.conf
        EXPOSE 8080
        CMD ["/bin/sh","-c","echo boot >> /data/boots.txt; exec nginx -g 'daemon off;'"]
        """.ReplaceLineEndings("\n");

    /// <summary>What the app is actually serving right now, fetched from inside the host.</summary>
    private async Task<string> ServedBodyAsync(string slug)
    {
        var (_, container) = await host.DockerAsync("ps", "--filter", $"label=rask.app={slug}", "--format", "{{.Names}}");
        var (_, body) = await host.DockerAsync("exec", container.Trim(), "wget", "-qO-", "http://127.0.0.1:8080/health");
        return body.Trim();
    }

    /// <summary>A second command against the same project directory (each verb gets a fresh console).</summary>
    private DeployCommand Command(string project, StringConsole console, string? runnerTemp = null) =>
        new(console, new SystemFileSystem(), new EnvScopedProcessRunner(host.Environment, host.Executables), project)
        {
            ReadinessDelay = TimeSpan.FromMilliseconds(500),
            ReadinessAttempts = 30,
            ShareSshConnection = true,
            ReadEnvironment = name => runnerTemp is null ? null : name switch { "GITHUB_ACTIONS" => "true", "RUNNER_TEMP" => runnerTemp, _ => null },
        };

    /// <summary>
    /// Set up a project directory holding the app's Dockerfile and a <see cref="DeployCommand"/> wired to the
    /// real filesystem and a process runner scoped to the fixture's ssh identity. Skips when the gate is off
    /// or the fake VPS couldn't start, so a machine without Docker reports SKIPPED rather than failing.
    /// </summary>
    private string Start(out StringConsole console, out DeployCommand command)
    {
        Assert.SkipUnless(DeployE2E.Enabled, DeployE2E.SkipReason);

        // Deliberately a FAILURE, not another skip: the gate was explicitly asked for with
        // RASK_DEPLOY_E2E=1, so "the harness couldn't start" is a result the runner must see. Skipping
        // here would recreate exactly the fail-open hole the CLI build gates just had — a suite that
        // reports fine while verifying nothing.
        Assert.True(host.Unavailable is null, $"the deploy host gate was requested but its host is unusable — {host.Unavailable}");

        var project = Path.Combine(Path.GetTempPath(), "rask-deploy-e2e", "proj-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, "Dockerfile"), AppDockerfile.ReplaceLineEndings("\n"));

        console = new StringConsole();
        command = new DeployCommand(console, new SystemFileSystem(), new EnvScopedProcessRunner(host.Environment, host.Executables), project)
        {
            // The app answers immediately; asking every half second keeps the gate quick.
            ReadinessDelay = TimeSpan.FromMilliseconds(500),
            ReadinessAttempts = 30,
            // As the real CLI does: every docker step over one forwarded SSH connection.
            ShareSshConnection = true,
        };
        return project;
    }

    private static int CountBoots(string output) =>
        output.Split('\n').Count(l => l.Trim() == "boot");
}
