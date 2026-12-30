using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Cli.Scaffolding;

/// <summary>
///     The remembered settings of <c>rask deploy</c>, kept in <c>.rask/deploy.json</c> so a repeat deploy is a bare
///     <c>rask deploy</c>. Commit it: it holds no secret.
/// </summary>
/// <remarks>
///     A file that is not valid JSON is ignored with a warning naming the fault, and <c>rask doctor</c> reports it. Durations are
///     written <c>30m</c>, <c>90s</c> or <c>1h30m</c>; sizes are a number and a unit, <c>20GB</c>. A value that is not one stops
///     the deploy before it connects, naming the key.
/// </remarks>
/// <settings section="deploy.json" page="deployment" file=".rask/deploy.json" />
internal sealed class DeployConfig
{
    /// <summary>The login of the box, such as <c>deploy@box.example.com</c>; rewritten when the deploy makes the deploy login.</summary>
    public string? Host { get; set; }

    /// <summary>The one domain the app is served on — what a single <c>--domain</c> is remembered as.</summary>
    public string? Domain { get; set; }

    /// <summary>The domains the app is served on when there are several, the first being the primary. One name is <c>domain</c>.</summary>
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

    /// <summary>The hosts the proxy redirects to the primary domain with <c>308</c>, such as <c>*.example.com</c>.</summary>
    public string[]? Redirects { get; set; }

    /// <summary>The remembered redirects as one site string (<see cref="SiteDomains"/>), or <c>null</c>.</summary>
    [JsonIgnore]
    public string? RedirectSite => Redirects is { Length: > 0 } redirects ? string.Join(',', redirects) : null;

    /// <summary>Remember the redirect hosts of <paramref name="site"/> the way <see cref="RedirectSite"/> reads them back.</summary>
    public void SetRedirects(string? site) =>
        Redirects = site is null || SiteDomains.Hosts(site).Count == 0 ? null : [.. SiteDomains.Hosts(site)];

    /// <summary>The port the app is published on when there is no domain (default <c>8080</c>).</summary>
    public int? Port { get; set; }

    /// <summary>The app's name on the box (default: derived from the project).</summary>
    public string? Name { get; set; }

    /// <summary>The project to build (default: found from the current directory).</summary>
    public string? Project { get; set; }

    /// <summary>The path of the env file passed to the container. Its values are never stored.</summary>
    public string? EnvFile { get; set; }

    /// <summary>The HTTP path probed before traffic moves to the new version (default <c>/health</c>).</summary>
    public string? HealthPath { get; set; }

    /// <summary>When <c>true</c>, skip the HTTP health probe and gate only on the container running.</summary>
    public bool? HealthCheckDisabled { get; set; }

    /// <summary>A deeper path probed after <see cref="HealthPath"/>, one that opens the database, such as <c>/health/ready</c>.</summary>
    public string? ReadyPath { get; set; }

    /// <summary>
    ///     The names of the variables the last deploy was given, never their values. A deploy that does not supply one is refused.
    ///     <c>Rask:Version</c> is never recorded: every deploy names its own.
    /// </summary>
    public string[]? EnvKeys { get; set; }

    /// <summary>The port the app listens on inside its container (default <c>8080</c>, which every scaffolded Dockerfile uses).</summary>
    public int? ContainerPort { get; set; }

    /// <summary>How long the old version may finish its jobs before it is killed (default <c>30m</c>).</summary>
    public string? StopTimeout { get; set; }

    /// <summary>How long the image build may run in all (default <c>45m</c>).</summary>
    public string? BuildTimeout { get; set; }

    /// <summary>How long the migration step may take (default <c>1h</c>).</summary>
    public string? MigrateTimeout { get; set; }

    /// <summary>
    ///     How long a deploy waits for the running version's uninterruptible jobs to end before it changes anything (default
    ///     <c>30m</c>; <c>0s</c> not to wait). Past it the deploy fails, unless <c>--force</c>.
    /// </summary>
    public string? WaitForWork { get; set; }

    /// <summary>How long the build may print nothing (default <c>15m</c>).</summary>
    public string? BuildIdleTimeout { get; set; }

    /// <summary>The build cache the clean-up after a deploy leaves on the box (default <c>20GB</c>).</summary>
    public string? BuildCacheKeep { get; set; }

    /// <summary>The free space below which a deploy is refused before it builds (default <c>3GiB</c>).</summary>
    public string? MinFreeDisk { get; set; }

    /// <summary>The free space below which a deploy warns and goes on (default 10 GiB, or a fifth of a smaller disk).</summary>
    public string? WarnFreeDisk { get; set; }

    /// <summary>
    ///     Host directories mounted into the app's containers, each <c>host-path:container-path[:ro]</c>, such as the directory a
    ///     database server writes its backups into (<see href="https://rask.sh/docs/guides/database-backups/">Database backups</see>).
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
