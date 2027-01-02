using System.Globalization;
using static Rask.Cli.Commands.DeployEnvironment;
using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

/// <summary>
/// Nothing a deploy replaces is removed before what replaces it is healthy, and nothing that failed is removed without its
/// log. The running version, when it has to stop first, is HELD — stopped and set aside as <c>{app}-held</c> — and started
/// again when the new one does not come up (and the database still suits it); a new version that does not come up is
/// PARKED — its whole log saved onto the box and its tail said, then stopped and kept as <c>{app}-failed</c>.
/// </summary>
internal sealed partial class DeployCommand
{
    /// <summary>How many of a failed container's last log lines the deploy's own output shows.</summary>
    private const int FailedLogTail = 60;

    /// <summary>Where on the app's data volume a failed container's whole log is saved.</summary>
    internal const string DeployLogsPath = "/data/deploy-logs";

    /// <summary>
    /// Stops <paramref name="container"/> within <paramref name="budget"/> and sets it aside as <see cref="DockerCommands.HeldContainer"/>.
    /// <c>(true, null)</c> when there was none to stop (a first deploy); <c>(false, null)</c>, said, when it could not be set
    /// aside — then nothing was removed, and a container that stopped was started again.
    /// </summary>
    private async Task<(bool Ok, HeldContainer? Held)> HoldAsync(
        string host, string slug, string container, TimeSpan budget, CancellationToken cancellationToken, string? advice = null)
    {
        var stop = new ContainerStop(Console, _process, _workingDirectory, budget) { ReportDelay = StopReportDelay, Clock = Clock, Advice = advice };
        switch (await stop.StopAsync(host, container, cancellationToken).ConfigureAwait(false))
        {
            case StopResult.Absent:
                return (true, null);
            case StopResult.Unknown:
                Console.WriteErrorLine($"Lost touch with {HostName(host)} while {container} was stopping — not deploying. Check `rask deploy status`; nothing was removed.", ConsoleStyle.Error);
                return (false, null);
        }

        var held = new HeldContainer(container, HeldContainer(slug));
        // One an earlier deploy left — the version before a recovered failure — gives its name back.
        await Run(BuildRemoveArguments(host, held.Name), cancellationToken).ConfigureAwait(false); // ignore-absent
        if (await Run(BuildRenameArguments(host, container, held.Name), cancellationToken).ConfigureAwait(false) == 0)
        {
            Console.WriteLine($"  {container} is stopped and kept as {held.Name} until the new version is healthy.", ConsoleStyle.Dim);
            return (true, held);
        }

        await Run(BuildStartArguments(host, container), cancellationToken).ConfigureAwait(false);
        Console.WriteErrorLine($"Could not set {container} aside (`docker rename` failed) — started it again and stopped the deploy. Nothing was removed.", ConsoleStyle.Error);
        return (false, null);
    }

    /// <summary>Starts the held version again under the name it served as, and waits until it serves; false when it does not.</summary>
    private async Task<bool> RestoreHeldAsync(string host, HeldContainer held, ServingCheck serving, CancellationToken cancellationToken)
    {
        WriteHeading($"Starting {held.Original} again…");
        return await Run(BuildRenameArguments(host, held.Name, held.Original), cancellationToken).ConfigureAwait(false) == 0
            && await Run(BuildStartArguments(host, held.Original), cancellationToken).ConfigureAwait(false) == 0
            && await ServesAsync(host, held.Original, serving, cancellationToken).ConfigureAwait(false) is null;
    }

    /// <summary>The held version, once what replaced it is healthy: removed (it is stopped, and nothing will start it again).</summary>
    private async Task DropHeldAsync(string host, HeldContainer? held, CancellationToken cancellationToken)
    {
        if (held is { } stopped)
        {
            await Run(BuildRemoveArguments(host, stopped.Name), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>What to do when the held version could not be started again: it is kept, and the way back said.</summary>
    private void SayHeldDidNotComeBack(string host, string slug, HeldContainer held)
    {
        Console.WriteErrorLine($"{held.Original} did not come back up — {slug} is DOWN. Nothing was deleted.", ConsoleStyle.Error);
        Console.WriteErrorLine($"  Its log: docker -H ssh://{host} logs {held.Original}. Start it by hand: docker -H ssh://{host} start {held.Original}", ConsoleStyle.Error);
    }

    /// <summary>
    /// Whether <paramref name="container"/> serves: running, answering the health path, then the readiness path. Null when it
    /// does; else what it failed, said as the deploy reports it.
    /// </summary>
    private async Task<string?> ServesAsync(string host, string container, ServingCheck serving, CancellationToken cancellationToken)
    {
        if (!await WaitUntilRunningAsync(host, container, cancellationToken).ConfigureAwait(false))
        {
            return $"{container} exited before it was ready.";
        }

        if (serving.HealthEnabled && !await WaitUntilHealthyAsync(host, container, serving.HealthPath, serving.ContainerPort, cancellationToken).ConfigureAwait(false))
        {
            return $"{container} is running but failed its HTTP health check at {serving.HealthPath}.";
        }

        if (serving.ReadyPath is { } ready && !await WaitUntilHealthyAsync(host, container, ready, serving.ContainerPort, cancellationToken).ConfigureAwait(false))
        {
            return $"{container} answers {serving.HealthPath} but failed its readiness probe at {ready}.";
        }

        return null;
    }

    /// <summary>
    /// A new version that did not come up: its log saved (<see cref="SaveFailedLogsAsync"/>), then it is stopped and kept as
    /// <see cref="DockerCommands.FailedContainer"/> — which frees its own name for the version that comes back.
    /// </summary>
    private async Task ParkFailedAsync(string host, string slug, string container, IReadOnlyList<string> env, CancellationToken cancellationToken)
    {
        await SaveFailedLogsAsync(host, slug, container, env, cancellationToken).ConfigureAwait(false);

        // Stopped by hand, so its restart policy never brings a broken version back up on its own.
        await Run(BuildStopArguments(host, container, TimeSpan.FromSeconds(10)), cancellationToken).ConfigureAwait(false);
        var failed = FailedContainer(slug);
        await Run(BuildRemoveArguments(host, failed), cancellationToken).ConfigureAwait(false); // the one before, whose log was saved then
        if (await Run(BuildRenameArguments(host, container, failed), cancellationToken).ConfigureAwait(false) == 0)
        {
            Console.WriteErrorLine($"  Kept the failed version, stopped, as {failed}: docker -H ssh://{host} logs {failed}", ConsoleStyle.Dim);
            return;
        }

        // Its name could not be freed by a rename; its log is saved, so it may go.
        await Run(BuildRemoveArguments(host, container), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves <paramref name="container"/>'s whole log — both streams, in order, every value this deploy passed masked —
    /// onto the box, in the app's data volume (<see cref="DeployLogsPath"/>), and shows its tail in the deploy's output.
    /// Done before anything removes the container: a failed start that leaves no log behind cannot be diagnosed.
    /// </summary>
    private async Task SaveFailedLogsAsync(string host, string slug, string container, IReadOnlyList<string> env, CancellationToken cancellationToken)
    {
        var logs = await Capture(BuildLogsArguments(host, container, tail: "all", timestamps: true), cancellationToken).ConfigureAwait(false);
        var lines = InOrder(logs.StandardOutput, logs.StandardError).Select(line => MaskSecrets(line, env)).ToList();
        if (lines.Count == 0)
        {
            Console.WriteErrorLine($"  {container} wrote no log.", ConsoleStyle.Dim);
            return;
        }

        await Console.Error.WriteLineAsync($"── the last {Math.Min(FailedLogTail, lines.Count)} of {lines.Count} lines {container} logged ──", cancellationToken).ConfigureAwait(false);
        await Console.Error.WriteLineAsync(string.Join('\n', lines.TakeLast(FailedLogTail)), cancellationToken).ConfigureAwait(false);

        var file = $"{container}-{Clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}.log";
        var staging = Path.Combine(Path.GetTempPath(), $"rask-logs-{Guid.NewGuid():N}");
        var folder = Path.Combine(staging, Path.GetFileName(DeployLogsPath));
        try
        {
            _fileSystem.CreateDirectory(folder);
            _fileSystem.WriteSecretText(Path.Combine(folder, file), string.Join('\n', lines) + "\n");
            var copied = await Run(BuildCopyIntoArguments(host, folder, container, Path.GetDirectoryName(DeployLogsPath)!.Replace('\\', '/')), cancellationToken).ConfigureAwait(false) == 0;
            Console.WriteErrorLine(
                copied
                    ? $"  Its whole log is saved on the box: {DeployLogsPath}/{file} in the {slug}-data volume."
                    : $"  Its whole log could not be copied onto the box; `docker logs {container}` there still has it.",
                ConsoleStyle.Dim);
        }
        finally
        {
            _fileSystem.TryDeleteDirectory(staging);
        }
    }

    // Both streams of a `docker logs --timestamps`, one list in the order they were written (each line starts with its
    // RFC 3339 time; a stable sort keeps each stream's own order where two lines share one).
    private static IEnumerable<string> InOrder(string output, string error) =>
        output.Split('\n').Concat(error.Split('\n'))
            .Select(static line => line.TrimEnd('\r'))
            .Where(static line => line.Length > 0)
            .OrderBy(static line => line.IndexOf(' ', StringComparison.Ordinal) is var space and > 0 ? line[..space] : line, StringComparer.Ordinal);
}
