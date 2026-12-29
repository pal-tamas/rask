using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Cli.Scaffolding;

/// <summary>
/// The remembered settings for <c>rask deploy</c>, persisted at <c>.rask/deploy.json</c> so a repeat
/// deploy is a bare <c>rask deploy</c>. Convenience only — the server's live container labels remain the
/// multi-app source of truth. <strong>Secrets are never stored</strong>: only the <c>--env-file</c> path
/// is remembered, not the values inside it.
/// </summary>
internal sealed class DeployConfig
{
    public string? Host { get; set; }

    /// <summary>The one domain the app is served on — what a single <c>--domain</c> is remembered as.</summary>
    public string? Domain { get; set; }

    /// <summary>
    /// The domains the app is served on when there are several (<c>--domain fleet.example --domain www.fleet.example</c>),
    /// the first being the primary. Written instead of <see cref="Domain"/> only then, so a one-domain file
    /// stays exactly what an older Rask wrote and reads.
    /// </summary>
    public string[]? Domains { get; set; }

    /// <summary>The remembered domains as one site string (<see cref="SiteDomains"/>), whichever field holds them.</summary>
    [JsonIgnore]
    public string? Site => Domains is { Length: > 0 } domains ? string.Join(',', domains) : Domain;

    /// <summary>Remember <paramref name="site"/> the way <see cref="Site"/> reads it back.</summary>
    public void SetSite(string? site)
    {
        var hosts = site is null ? [] : SiteDomains.Hosts(site);
        Domain = hosts.Count == 1 ? hosts[0] : null;
        Domains = hosts.Count > 1 ? [.. hosts] : null;
    }

    /// <summary>
    /// The hosts the proxy redirects to the primary domain (<c>--redirect '*.example.com'</c>), or <c>null</c> when
    /// there are none — absent from the file then, so a deploy.json without redirects is what an older Rask wrote.
    /// </summary>
    public string[]? Redirects { get; set; }

    /// <summary>The remembered redirects as one site string (<see cref="SiteDomains"/>), or <c>null</c>.</summary>
    [JsonIgnore]
    public string? RedirectSite => Redirects is { Length: > 0 } redirects ? string.Join(',', redirects) : null;

    /// <summary>Remember the redirect hosts of <paramref name="site"/> the way <see cref="RedirectSite"/> reads them back.</summary>
    public void SetRedirects(string? site) =>
        Redirects = site is null || SiteDomains.Hosts(site).Count == 0 ? null : [.. SiteDomains.Hosts(site)];

    public int? Port { get; set; }

    public string? Name { get; set; }

    public string? Project { get; set; }

    public string? EnvFile { get; set; }

    /// <summary>The HTTP path <c>rask deploy</c> probes to confirm readiness before switching traffic (default <c>/health</c>).</summary>
    public string? HealthPath { get; set; }

    /// <summary>When <c>true</c>, skip the HTTP health probe and gate only on the container running.</summary>
    public bool? HealthCheckDisabled { get; set; }

    /// <summary>
    /// A deeper readiness path probed after <see cref="HealthPath"/> before traffic moves — one that opens the database,
    /// such as <c>/health/ready</c>. A new version that fails it is rolled back like one that fails the health check.
    /// Absent unless the app sets one (<c>--ready-path</c>).
    /// </summary>
    public string? ReadyPath { get; set; }

    /// <summary>
    /// The <b>names</b> of the environment variables this app was last deployed with — never their values.
    ///
    /// <para>Values deliberately aren't remembered: this file is committed. But forgetting that the
    /// variables <em>exist</em> is how a redeploy silently starts the app without its database password.
    /// Recording the keys lets the next deploy notice one is missing and refuse, instead of shipping a
    /// half-configured app that starts, answers its health check, and is quietly broken.</para>
    /// </summary>
    public string[]? EnvKeys { get; set; }

    /// <summary>
    /// The port the app listens on <em>inside</em> its container — what the proxy is pointed at and what the
    /// health probe hits (default <c>8080</c>, which every Dockerfile <c>rask new --docker</c> emits uses).
    /// Only needed for a hand-written Dockerfile that listens elsewhere.
    /// </summary>
    public int? ContainerPort { get; set; }

    /// <summary>
    /// How long a deploy lets the container it replaces finish the jobs it is running — <c>"30m"</c>, <c>"90s"</c>,
    /// <c>"1h30m"</c> (default <c>30m</c>). The old container claims no new job from the moment traffic has moved;
    /// past this it is killed. A longer <see cref="WaitForWork"/> raises it. The app's own shutdown budget is cut from
    /// the same number (see <c>ShutdownBudget</c>).
    /// </summary>
    public string? StopTimeout { get; set; }

    /// <summary>
    /// How long the image build may run in all (default <c>45m</c>) before the deploy stops it and the previous version
    /// keeps serving. Absent unless an app needs more.
    /// </summary>
    public string? BuildTimeout { get; set; }

    /// <summary>
    /// How long the migration step — the new image's <c>rask db migrate</c>, run before the app starts — may take (default
    /// <c>1h</c>) before the deploy stops it. Absent unless an app needs more.
    /// </summary>
    public string? MigrateTimeout { get; set; }

    /// <summary>
    /// How long a deploy waits for the running version's uninterruptible jobs (<c>Jobs.Enqueue(job).Uninterruptible()</c>)
    /// to end before it stops or replaces it — <c>"30m"</c> by default, written like <c>"1h"</c>, or <c>"0s"</c> not to wait.
    /// Past it the deploy changes nothing and fails, unless <c>--force</c>. Absent unless an app needs another.
    /// </summary>
    public string? WaitForWork { get; set; }

    /// <summary>
    /// How long the build may print nothing (default <c>15m</c>) — a download stalled inside it, or a dead connection.
    /// Raise it only for a step that is silent that long by design.
    /// </summary>
    public string? BuildIdleTimeout { get; set; }

    /// <summary>
    /// The build cache the clean-up after a deploy (and <c>rask host clean</c>) leaves on the box — <c>"20GB"</c> by
    /// default, written like <c>"40GB"</c> or <c>"512MB"</c>. Absent unless an app needs more or less.
    /// </summary>
    public string? BuildCacheKeep { get; set; }

    /// <summary>The free space below which a deploy is refused before it builds — <c>"3GiB"</c> by default.</summary>
    public string? MinFreeDisk { get; set; }

    /// <summary>
    /// The free space below which a deploy warns and goes on — by default 10 GiB, or a fifth of a smaller disk.
    /// At least <see cref="MinFreeDisk"/>.
    /// </summary>
    public string? WarnFreeDisk { get; set; }

    /// <summary>
    /// Host directories mounted into the app's containers, each <c>host-path:container-path[:ro]</c> — the directory a
    /// database server writes its backups into, mounted where the app picks them up
    /// (<c>"/srv/mssql/shop/backup:/var/opt/mssql/backup"</c>, docs/database-backups.md). Absent unless the app needs one.
    /// </summary>
    public string[]? Volumes { get; set; }

    /// <summary>How <c>rask db rehearse</c> rehearses the migrations on a copy of production (<see cref="RehearsalSettings"/>).</summary>
    public RehearsalSettings? Rehearsal { get; set; }

    /// <summary>The <c>.rask/deploy.json</c> path under <paramref name="workingDirectory"/>.</summary>
    public static string PathFor(string workingDirectory) =>
        Path.Combine(workingDirectory, ".rask", "deploy.json");

    /// <summary>
    ///     Load the persisted config, or an empty one when the file is absent or unreadable. Pass
    ///     <paramref name="console" /> so an unreadable file is reported rather than silently ignored.
    /// </summary>
    public static DeployConfig Load(IFileSystem fileSystem, string workingDirectory, IConsole? console = null)
    {
        var path = PathFor(workingDirectory);
        if (!fileSystem.FileExists(path))
        {
            return new DeployConfig();
        }

        try
        {
            return JsonSerializer.Deserialize(fileSystem.ReadAllText(path), DeployConfigJsonContext.Default.DeployConfig)
                ?? new DeployConfig();
        }
        catch (JsonException ex)
        {
            // A hand-edited or corrupt file shouldn't wedge a deploy — fall back to flags/defaults. But
            // it must not do so in silence: a typo'd config looked exactly like no config at all, and
            // the remembered host quietly vanished with nothing said (#599).
            console?.WriteErrorLine(
                $"Ignoring {path}: it isn't valid JSON ({ex.Message.TrimEnd('.')}). Falling back to "
                + "flags and defaults — fix or delete the file to use it again.",
                ConsoleStyle.Warning);
            return new DeployConfig();
        }
    }

    /// <summary>
    ///     The reason this config can't be read, or <c>null</c> when there is nothing wrong with it.
    ///     What <c>rask doctor</c> reports; <see cref="Load" /> uses the same check to warn in passing.
    /// </summary>
    public static string? DescribeProblem(IFileSystem fileSystem, string workingDirectory)
    {
        var path = PathFor(workingDirectory);
        if (!fileSystem.FileExists(path))
        {
            return null;
        }

        try
        {
            JsonSerializer.Deserialize(fileSystem.ReadAllText(path), DeployConfigJsonContext.Default.DeployConfig);
            return null;
        }
        catch (JsonException ex)
        {
            return $"{path} isn't valid JSON: {ex.Message.TrimEnd('.')}.";
        }
    }

    /// <summary>Write the config to <c>.rask/deploy.json</c> (creating the <c>.rask</c> directory).</summary>
    public void Save(IFileSystem fileSystem, string workingDirectory)
    {
        var path = PathFor(workingDirectory);
        fileSystem.CreateDirectory(Path.GetDirectoryName(path)!);
        fileSystem.WriteAllText(path, JsonSerializer.Serialize(this, DeployConfigJsonContext.Default.DeployConfig));
    }
}
