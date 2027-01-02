using System.Globalization;

namespace Rask.Cli.Commands;

/// <summary>
/// How long each step of a deploy may take before it is given up on: a stalled step fails, named, instead of holding
/// the deploy (and its lock) for as long as the connection stays open. Only the old colour's drain is meant to be long,
/// and <c>stopTimeout</c> bounds it; a build is bounded twice — in all (<see cref="Build"/>) and by how long it may
/// print nothing (<see cref="BuildIdle"/>), which is what a stalled download inside it looks like.
/// </summary>
internal sealed record DeployDeadlines(TimeSpan Step, TimeSpan Build, TimeSpan BuildIdle, TimeSpan Progress)
{
    /// <summary>The <c>.rask/deploy.json</c> key for <see cref="Build"/>.</summary>
    internal const string BuildKey = "buildTimeout";

    /// <summary>The <c>.rask/deploy.json</c> key for <see cref="BuildIdle"/>.</summary>
    internal const string BuildIdleKey = "buildIdleTimeout";

    /// <summary>The <c>.rask/deploy.json</c> key for <see cref="Migrate"/>.</summary>
    internal const string MigrateKey = "migrateTimeout";

    internal static readonly TimeSpan DefaultBuild = TimeSpan.FromMinutes(45);

    /// <summary>
    /// How long the migration step may run by default: an hour. A migration that rewrites every row of a large table takes
    /// minutes, and it runs while the app is down only when it is exclusive — cutting it short there leaves the app down
    /// for nothing, so the default is generous and <c>"migrateTimeout"</c> raises it.
    /// </summary>
    internal static readonly TimeSpan DefaultMigrate = TimeSpan.FromHours(1);

    /// <summary>The longest <c>"migrateTimeout"</c> takes.</summary>
    internal static readonly TimeSpan MaximumMigrate = TimeSpan.FromHours(24);

    internal static readonly TimeSpan DefaultBuildIdle = TimeSpan.FromMinutes(15);

    internal static readonly TimeSpan MinimumBuild = TimeSpan.FromMinutes(1);

    internal static readonly TimeSpan MaximumBuild = TimeSpan.FromHours(6);

    /// <summary>
    /// The most one prune after a deploy may take. It runs under the box's lock, whose lease is fixed
    /// (<see cref="ProxyCommands.LockLeaseSeconds"/>): the image prune and the build-cache prune together must end
    /// before it does, or another deploy could take the lock while they still run.
    /// </summary>
    internal static readonly TimeSpan Prune = TimeSpan.FromMinutes(4);

    /// <summary>
    /// The most one of the app's own commands (<c>rask db pending</c>, <c>rask jobs busy</c>) in a one-off container may
    /// take. It answers in seconds; one still running after this started its server instead — a host that ignores the
    /// command — and every second more is a second copy of the app at work beside the one serving, so it is cut short.
    /// </summary>
    internal static readonly TimeSpan AppCommand = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long the new image's <c>rask db migrate</c> — its own step, before the app starts — may run before the deploy
    /// stops it. It is followed, not held to one call's deadline: its output streams into the deploy's, with a line every
    /// <see cref="Progress"/> while it runs.
    /// </summary>
    public TimeSpan Migrate { get; init; } = DefaultMigrate;

    /// <summary>Every other docker call — a tag, a run, an inspect, a probe, a proxy reload — answers in seconds.</summary>
    internal static DeployDeadlines Default { get; } = new(TimeSpan.FromMinutes(5), DefaultBuild, DefaultBuildIdle, TimeSpan.FromMinutes(1));

    /// <summary>
    /// The deadline for one docker call, or <c>null</c> for none: <c>logs --follow</c> runs until the user stops it,
    /// and <c>stop -t N</c> waits out the app's own stop budget, so it gets that on top of a step.
    /// </summary>
    internal TimeSpan? For(IReadOnlyList<string> arguments) =>
        Verb(arguments) switch
        {
            // A load receives a whole image built here: it may take as long as building it on the box would have.
            "build" or "load" => Build,
            // On a runner, the build and the copies of its cache mounts go to the runner's own BuildKit (RunnerBuildCache).
            "buildx" when arguments.Contains("build", StringComparer.Ordinal) => Build,
            "image" or "builder" when arguments.Contains("prune", StringComparer.Ordinal) => Step < Prune ? Step : Prune,
            "logs" when arguments.Contains("--follow", StringComparer.Ordinal) || arguments.Contains("-f", StringComparer.Ordinal) => null,
            "stop" when StopSeconds(arguments) is { } seconds => Step + TimeSpan.FromSeconds(seconds),
            "run" when IsAppCommand(arguments) => Step < AppCommand ? Step : AppCommand,
            // The app's own backup, copy or restore inside the running container (AppExec): as long as a migration may take.
            "exec" when arguments.Contains("rask", StringComparer.Ordinal) => Migrate,
            _ => Step,
        };

    /// <summary>The docker subcommand, past the <c>-H ssh://…</c> a deploy puts in front of every remote call.</summary>
    internal static string Verb(IReadOnlyList<string> arguments)
    {
        var at = arguments.Count > 1 && string.Equals(arguments[0], "-H", StringComparison.Ordinal) ? 2 : 0;
        return arguments.Count > at ? arguments[at] : string.Empty;
    }

    // `… <image> rask <group> <command>`: one of the app's own commands, run in a one-off container.
    private static bool IsAppCommand(IReadOnlyList<string> arguments) =>
        arguments.Count > 3 && string.Equals(arguments[^3], "rask", StringComparison.Ordinal);

    private static int? StopSeconds(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i + 1 < arguments.Count; i++)
        {
            if (string.Equals(arguments[i], "-t", StringComparison.Ordinal)
                && int.TryParse(arguments[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            {
                return seconds;
            }
        }

        return null;
    }
}
