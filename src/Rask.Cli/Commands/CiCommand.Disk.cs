using System.Globalization;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask ci disk</c> — the box's disk read from its runner (a container on the box: its <c>/</c> is the box's), so CI never
/// fills the disk production runs on. <c>check</c> (daily): over 80% warns and raises the issue "VPS disk almost full".
/// <c>guard</c> (at the start of a job): over 70% clears this runner's stale temp files and, with <c>--sweep</c>, the box's CI
/// leftovers and build cache older than 72h (<see cref="SweepBoxAsync"/>); still over 85% it fails the job and raises the issue.
/// </summary>
internal sealed partial class CiCommand
{
    /// <summary>The issue every run that finds the disk full comments on.</summary>
    internal const string DiskIssueTitle = "VPS disk almost full";

    internal const int WarnPercent = 80;
    internal const int CleanPercent = 70;
    internal const int StopPercent = 85;

    /// <summary>What this runner's stale temp files are cleared with: its own, an hour old, at /tmp's top.</summary>
    internal const string TempCleanup = "find /tmp -mindepth 1 -maxdepth 1 -user \"$(id -u)\" -mmin +60 -exec rm -rf {} + 2>/dev/null || true";

    /// <summary>How full <c>/</c> is, in percent as <c>df</c> rounds it (up); a test swaps it.</summary>
    internal Func<int> ReadUsedPercent { get; set; } = static () =>
    {
        var root = new DriveInfo("/");
        var used = root.TotalSize - root.TotalFreeSpace;
        return (int)Math.Ceiling(100.0 * used / Math.Max(1, used + root.AvailableFreeSpace));
    };

    private async Task<int> DiskAsync(string mode, bool sweep, CancellationToken cancellationToken)
    {
        var used = ReadUsedPercent();
        await Console.Out.WriteLineAsync($"disk: / is {used}% used".AsMemory(), cancellationToken).ConfigureAwait(false);
        if (mode is "check")
        {
            if (used > WarnPercent)
            {
                await Console.Out.WriteLineAsync($"::warning::The box's / is {used}% used (over {WarnPercent}%).".AsMemory(), cancellationToken).ConfigureAwait(false);
                await RaiseDiskIssueAsync(
                    $"The box's / is **{used}% used** (the daily check warns over {WarnPercent}%). The weekly `rask ci sweep` prunes the build cache older than 7 days and CI's leftovers; what is left is production's (volumes, backups) - look at `docker system df` and /srv on the box.",
                    cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }

        if (used > CleanPercent)
        {
            await Console.Out.WriteLineAsync($"::warning::The box's / is {used}% used: clearing CI's leftovers.".AsMemory(), cancellationToken).ConfigureAwait(false);
            await _process.RunAsync("sh", ["-c", TempCleanup], null, cancellationToken).ConfigureAwait(false);
            if (sweep && ReadBox(null) is { } found
                && !await SweepBoxAsync(found.Host, found.Box, "72h", cancellationToken).ConfigureAwait(false))
            {
                await Console.Out.WriteLineAsync("::warning::The box's sweep failed; going on.".AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            used = ReadUsedPercent();
            await Console.Out.WriteLineAsync($"disk: / is {used}% used after the cleanup".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        if (used <= StopPercent)
        {
            return 0;
        }

        await Console.Out.WriteLineAsync($"::error::The box's / is {used}% used, over {StopPercent}% after the cleanup: this job stops before it fills the disk production runs on. Free space on the box (docker system df; never the volumes), then re-run.".AsMemory(), cancellationToken).ConfigureAwait(false);
        await RaiseDiskIssueAsync(
            $"A CI job stopped: the box's / is **{used}% used**, over {StopPercent}% after CI's own cleanup (stale temp files, build cache older than 72h).",
            cancellationToken).ConfigureAwait(false);
        return 1;
    }

    /// <summary>Raises the disk issue with <c>df -h /</c> and the run's link; a failure to reach GitHub is said, not fatal.</summary>
    private async Task RaiseDiskIssueAsync(string message, CancellationToken cancellationToken)
    {
        using var http = CreateHttpClient();
        if (GitHubRest.FromEnvironment(ReadEnvironment, http) is not { } github)
        {
            return;
        }

        var df = await _process.CaptureAsync("df", ["-h", "/"], null, cancellationToken).ConfigureAwait(false);
        var run = string.Create(
            CultureInfo.InvariantCulture,
            $"{ReadEnvironment("GITHUB_SERVER_URL")}/{ReadEnvironment("GITHUB_REPOSITORY")}/actions/runs/{ReadEnvironment("GITHUB_RUN_ID")}");
        try
        {
            var said = await github.RaiseIssueAsync(DiskIssueTitle, $"{message}\n\n```\n{df.StandardOutput.TrimEnd()}\n```\n\nRun: {run}", cancellationToken)
                .ConfigureAwait(false);
            await Console.Out.WriteLineAsync(("disk: " + said).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Console.WriteErrorLine($"disk: the issue could not be raised: {ex.Message}", ConsoleStyle.Warning);
        }
    }
}
