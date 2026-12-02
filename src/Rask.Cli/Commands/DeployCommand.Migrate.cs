using System.Globalization;
using static Rask.Cli.Commands.CaddyRouting;
using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

/// <summary>
/// The new image's migrations run as a deploy step of their own, before the app starts: a one-off container of the new
/// image (<c>rask db migrate</c>, the app's environment, volume and network), its output streamed into the deploy's, held
/// to <see cref="DeployDeadlines.Migrate"/> — not to the health check's minute. Only once it has succeeded does the app
/// start, so the health wait never runs beside a migration: an app that migrates on start, as Rask apps do, finds
/// nothing left to apply and answers in seconds.
/// </summary>
internal sealed partial class DeployCommand
{
    /// <summary>How long a migration step that ran out of time gets to stop on its own (and roll back) before it is killed.</summary>
    private static readonly TimeSpan MigrateStopGrace = TimeSpan.FromSeconds(60);

    // The exclusive migrations this deploy runs, which the new container carries as its rask.rewrote label.
    private IReadOnlyList<string> _rewrites = [];

    /// <summary>
    /// What the new image would migrate, asked before anything of the running version is stopped; <see cref="PendingMigrations.None"/>
    /// when there is nothing to ask about (a first deploy, a rollback). Null when the image could not say (said).
    /// </summary>
    private async Task<PendingMigrations?> PlanMigrationsAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, bool asks, CancellationToken cancellationToken)
    {
        var pending = asks ? await PendingMigrationsAsync(host, slug, domain, env, tag, cancellationToken).ConfigureAwait(false) : PendingMigrations.None;
        if (pending is null)
        {
            _rewrites = [];
            return null;
        }

        var unserved = string.Equals(tag, CurrentTag, StringComparison.Ordinal)
            ? await RewroteUnservedAsync(host, slug, cancellationToken).ConfigureAwait(false)
            : [];
        _rewrites = [.. unserved.Union(pending.Exclusive, StringComparer.Ordinal)];
        return pending;
    }

    /// <summary>
    /// What a version that never came up rewrote the rows with: the <c>rask.rewrote</c> of the one a failed start parked
    /// (<see cref="DockerCommands.FailedContainer"/>), while nothing of the app has served since. Its migrations committed,
    /// so the image deployed now finds them applied and nothing pending — yet it is the first version to serve the rewritten
    /// rows, and <c>rask deploy rollback</c> must still refuse past it. Empty otherwise.
    /// </summary>
    private async Task<IReadOnlyList<string>> RewroteUnservedAsync(string host, string slug, CancellationToken cancellationToken)
    {
        var failed = FailedContainer(slug);
        var parked = await Capture(BuildContainerLabelArguments(host, failed, RewroteLabel), cancellationToken).ConfigureAwait(false);
        if (parked.ExitCode != 0 || ContainerLabel(parked.StandardOutput) is not { Length: > 0 } rewrote)
        {
            return [];
        }

        // One that serves came after it — a deploy since, or the held version started by hand — and carries its own story.
        var listing = await Capture(BuildListArguments(host), cancellationToken).ConfigureAwait(false);
        if (listing.ExitCode == 0 && ParseDeployedApps(listing.StandardOutput).Any(a => string.Equals(a.App, slug, StringComparison.Ordinal)))
        {
            return [];
        }

        Console.WriteLine(
            $"  {failed} ran {rewrote.Replace(",", ", ", StringComparison.Ordinal)} before it failed, and nothing of {slug} has served since: "
            + "this version carries it, so `rask deploy rollback` still refuses to go back past the rewritten rows.",
            ConsoleStyle.Dim);
        return rewrote.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>The new container's <c>rask.rewrote</c> label: null when this deploy rewrites nothing (a rollback never does).</summary>
    private string? Rewrote => _rewrites.Count == 0 ? null : string.Join(",", _rewrites);

    /// <summary>
    /// Runs <paramref name="pending"/> as their own step; true once applied. On a failure the step's container is kept
    /// (stopped) with its log, which is saved onto the box and its tail said, and — when the running version was held
    /// for an exclusive migration — what happens to it is decided by whether the migration committed
    /// (<see cref="AfterFailedMigrationAsync"/>).
    /// </summary>
    private async Task<bool> MigrateFirstAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, PendingMigrations pending, HeldContainer? held,
        ServingCheck serving, CancellationToken cancellationToken)
    {
        if (!pending.Any)
        {
            return true;
        }

        var container = MigrateContainer(slug);
        if (await RunMigrationAsync(host, slug, domain, env, tag, pending, container, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        await SaveFailedLogsAsync(host, slug, container, env, cancellationToken).ConfigureAwait(false);
        if (held is { } stopped)
        {
            await AfterFailedMigrationAsync(host, slug, domain, env, tag, pending, stopped, serving, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            Console.WriteErrorLine($"The migration step failed — nothing that served was stopped, so the running {slug} (if any) keeps serving. Fix the migration and deploy again.", ConsoleStyle.Error);
        }

        return false;
    }

    private async Task<bool> RunMigrationAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, PendingMigrations pending, string container, CancellationToken cancellationToken)
    {
        // A step an earlier deploy left (failed, kept for its log — which that deploy saved) gives its name back.
        await Run(BuildRemoveArguments(host, container), cancellationToken).ConfigureAwait(false); // ignore-absent
        await Console.Out.WriteLineAsync(
            $"Migrating {slug} before it starts — {string.Join(", ", pending.All)} — in a one-off {container} (up to {StopTimeout.Format(Deadlines.Migrate)}, \"{DeployDeadlines.MigrateKey}\")…", cancellationToken).ConfigureAwait(false);

        var runtimeEnv = WriteEnvFile(slug, env);
        int started;
        try
        {
            started = await Run(BuildMigrateArguments(host, slug, domain, env, tag, runtimeEnv), cancellationToken).ConfigureAwait(false);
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
            Console.WriteErrorLine($"Could not start the migration step ({container}).", ConsoleStyle.Error);
            return false;
        }

        var exit = await FollowMigrationAsync(host, container, cancellationToken).ConfigureAwait(false);
        if (exit == 0)
        {
            await Run(BuildRemoveArguments(host, container), cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"  Migrated {slug}: {string.Join(", ", pending.All)}.", ConsoleStyle.Dim);
            return true;
        }

        Console.WriteErrorLine(
            exit is null
                ? $"The migration step ran past {StopTimeout.Format(Deadlines.Migrate)} — stopped it (a migration that has not committed rolls back). One that needs longer needs a higher \"{DeployDeadlines.MigrateKey}\" in .rask/deploy.json."
                : $"The migration step failed (exit {exit}) — its output is above.",
            ConsoleStyle.Error);
        return false;
    }

    /// <summary>
    /// Streams the step's output into the deploy's until it exits; its exit code, or null when it ran past
    /// <see cref="DeployDeadlines.Migrate"/> and was stopped. A stream that drops while the step still runs (the
    /// connection to the box, not the step) is picked up again — the step itself runs on the box, detached.
    /// </summary>
    private async Task<int?> FollowMigrationAsync(string host, string container, CancellationToken cancellationToken)
    {
        var started = Clock.GetTimestamp();
        var tail = "all";
        while (true)
        {
            var timedOut = await StreamUntilExitOrDeadlineAsync(host, container, tail, started, cancellationToken).ConfigureAwait(false);
            if (timedOut || (await IsRunningAsync(host, container, cancellationToken).ConfigureAwait(false) && Clock.GetElapsedTime(started) >= Deadlines.Migrate))
            {
                await Run(BuildStopArguments(host, container, MigrateStopGrace), cancellationToken).ConfigureAwait(false);
                return null;
            }

            if (!await IsRunningAsync(host, container, cancellationToken).ConfigureAwait(false))
            {
                var ended = await Capture(BuildExitCodeArguments(host, container), cancellationToken).ConfigureAwait(false);
                return int.TryParse(ended.StandardOutput.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? code : -1;
            }

            // The stream ended, the step did not: the connection dropped. Follow it again from here, after a pause.
            Console.WriteLine($"  Lost the output of {container}; it still runs on the box — following it again.", ConsoleStyle.Dim);
            tail = "0";
            await ReadinessSleep(ReadinessDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    // Follows the step's log until it ends; true when the migration deadline passed first (the follow is then stopped).
    private async Task<bool> StreamUntilExitOrDeadlineAsync(string host, string container, string tail, long started, CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var following = _process.RunTeeAsync("docker", BuildLogsArguments(host, container, tail, follow: true), _workingDirectory, static _ => { }, stop.Token);
        var timedOut = false;
        while (!following.IsCompleted)
        {
            await Task.WhenAny(following, Task.Delay(Deadlines.Progress, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (following.IsCompleted)
            {
                break;
            }

            var elapsed = Clock.GetElapsedTime(started);
            if (elapsed >= Deadlines.Migrate)
            {
                timedOut = true;
                await stop.CancelAsync().ConfigureAwait(false);
                break;
            }

            Console.WriteLine($"  … still migrating — {WholeSeconds(elapsed)} in (gives up after {StopTimeout.Format(Deadlines.Migrate)})", ConsoleStyle.Dim);
        }

        try
        {
            await following.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Stopped following at the deadline; the step is stopped next.
        }

        return timedOut;
    }

    private async Task<bool> IsRunningAsync(string host, string container, CancellationToken cancellationToken)
    {
        var result = await Capture(BuildInspectRunningArguments(host, container), cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 && result.StandardOutput.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    private static string WholeSeconds(TimeSpan span) => StopTimeout.Format(TimeSpan.FromSeconds((int)span.TotalSeconds));

    /// <summary>
    /// An exclusive migration failed with the running version held. The new image is asked again what is pending: when
    /// every exclusive migration still is, nothing committed and the held version is started again — the app serves as
    /// it did. When one committed, or the image cannot say, the held version stays stopped (its code would misread the
    /// rewritten rows) and the way out is said, step by step.
    /// </summary>
    private async Task AfterFailedMigrationAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, PendingMigrations pending, HeldContainer held,
        ServingCheck serving, CancellationToken cancellationToken)
    {
        var after = await PendingMigrationsAsync(host, slug, domain, env, tag, cancellationToken, sayUnanswered: false).ConfigureAwait(false);
        if (after is not null && after.StillPending(pending.Exclusive))
        {
            Console.WriteErrorLine($"{string.Join(", ", pending.Exclusive)} did not commit — the database is as it was, so the previous version can serve it again.", ConsoleStyle.Warning);
            if (await RestoreHeldAsync(host, held, serving, cancellationToken).ConfigureAwait(false))
            {
                Console.WriteLine($"{held.Original} serves again, as before the deploy. The deploy itself failed — fix the migration and deploy again.", ConsoleStyle.Warning);
                return;
            }

            SayHeldDidNotComeBack(host, slug, held);
            return;
        }

        Console.WriteErrorLine(
            after is null
                ? $"{slug} is DOWN. Could not ask the new image again whether {string.Join(", ", pending.Exclusive)} committed, so the previous version was NOT started again: if it did, its code would misread the rewritten rows."
                : $"{slug} is DOWN. {string.Join(", ", pending.Exclusive.Where(id => !after.All.Contains(id, StringComparer.Ordinal)))} committed before the step failed, so the previous version must not serve the database again — its code would misread the rewritten rows.",
            ConsoleStyle.Error);
        SayRecovery(host, held, failed: MigrateContainer(slug), pending.Exclusive, committed: after is not null);
    }

    /// <summary>
    /// The way out of a deploy that is down after an exclusive migration: what was kept (nothing is deleted), and the
    /// commands — forward (fix and deploy again), or back (only with the database restored from before the migration).
    /// </summary>
    private void SayRecovery(string host, HeldContainer held, string failed, IReadOnlyList<string> exclusive, bool committed)
    {
        var docker = $"docker -H ssh://{host}";
        var ids = string.Join(", ", exclusive);
        Console.WriteErrorLine("Nothing was deleted. Kept on the box, stopped:", ConsoleStyle.Error);
        Console.WriteErrorLine($"  {failed} — what failed; its log: {docker} logs {failed}", ConsoleStyle.Error);
        Console.WriteErrorLine($"  {held.Name} — the previous version, set aside as it was ({held.Original})", ConsoleStyle.Error);
        Console.WriteErrorLine("To recover:", ConsoleStyle.Error);
        if (!committed)
        {
            Console.WriteErrorLine($"  • see whether {ids} is in the database's __EFMigrationsHistory; when it is NOT, the previous version can serve again:", ConsoleStyle.Error);
            Console.WriteErrorLine($"      {docker} rename {held.Name} {held.Original} && {docker} start {held.Original}", ConsoleStyle.Error);
        }

        Console.WriteErrorLine($"  • forward: fix the new version and deploy again — `rask deploy` (or `rask deploy rollback` once one serves) finds {ids} applied and starts the app straight away.", ConsoleStyle.Error);
        Console.WriteErrorLine($"  • back: only with the database restored from a backup taken before {ids}; then {docker} rename {held.Name} {held.Original} && {docker} start {held.Original}", ConsoleStyle.Error);
    }
}
