using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

/// <summary>
/// A deploy never cuts work marked not to be interrupted (<c>Jobs.Enqueue(job).Uninterruptible()</c>): before it stops or
/// replaces the running version it asks that version <c>rask jobs busy</c>, and waits while any such job runs — up to
/// <see cref="WorkWait"/> (<c>--wait-for-work</c>, <c>"waitForWork"</c>), saying what it waits for. Past it the deploy stops
/// with nothing changed, unless <c>--force</c>.
/// </summary>
internal sealed partial class DeployCommand
{
    /// <summary>What <c>rask jobs busy</c> exits with while uninterruptible work runs (Rask.Server's AppCommand).</summary>
    internal const int BusyExitCode = 3;

    /// <summary>What an app exits with for a command it does not know — one from before <c>rask jobs busy</c>.</summary>
    private const int UsageExitCode = 2;

    /// <summary>How long a deploy waits for uninterruptible work by default.</summary>
    internal static readonly TimeSpan DefaultWorkWait = TimeSpan.FromMinutes(30);

    /// <summary>The longest wait <c>--wait-for-work</c> takes.</summary>
    internal static readonly TimeSpan MaximumWorkWait = TimeSpan.FromHours(24);

    /// <summary>The config key, as it appears in <c>.rask/deploy.json</c>.</summary>
    internal const string WorkWaitKey = "waitForWork";

    /// <summary>How long the deploy waits for uninterruptible work to end before it gives up.</summary>
    internal TimeSpan WorkWait { get; set; } = DefaultWorkWait;

    /// <summary>Whether <c>--force</c> deploys over uninterruptible work instead of waiting for it.</summary>
    internal bool ForceOverWork { get; set; }

    /// <summary>The pause between two asks of a busy version. Shortened in tests.</summary>
    internal TimeSpan WorkPollDelay { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How a pause between two asks is spent — replaced in tests, so a test moves its clock instead of sleeping.</summary>
    internal Func<TimeSpan, CancellationToken, Task> WorkSleep { get; set; } = Task.Delay;

    /// <summary>
    /// Waits until <paramref name="container"/> — the running version — has no uninterruptible work at run. True to go on:
    /// nothing runs (or nothing runs any more), nothing is there to ask, the version cannot say (it predates the command),
    /// or <c>--force</c>. False when the wait ran out, said; the deploy then changes nothing.
    /// </summary>
    private async Task<bool> WaitOutWorkAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string container, CancellationToken cancellationToken)
    {
        if (await RunningImageAsync(host, container, cancellationToken).ConfigureAwait(false) is not { } image)
        {
            return true; // nothing runs, so nothing is cut
        }

        var last = new WorkAnswer(BusyState.Free, []);
        IReadOnlyList<string> said = [];
        var poll = new ReadinessPoll
        {
            Interval = WorkPollDelay,
            Timeout = ForceOverWork ? TimeSpan.Zero : WorkWait,
            MaxAttempts = ForceOverWork ? 1 : int.MaxValue,
            Clock = Clock,
            Sleep = WorkSleep,
        };

        var free = await poll.UntilAsync(
            async () =>
            {
                last = await AskBusyAsync(host, slug, domain, env, image, cancellationToken).ConfigureAwait(false);
                if (last.State is BusyState.Busy or BusyState.Unknown && !ForceOverWork && !said.SequenceEqual(last.Lines, StringComparer.Ordinal))
                {
                    said = last.Lines;
                    SayWaiting(slug, last);
                }

                return last.State is BusyState.Free or BusyState.CannotSay;
            },
            cancellationToken).ConfigureAwait(false);

        return free || ForceOverWork ? Proceed(slug, last, waited: said.Count > 0) : Stuck(slug, last);
    }

    /// <summary>
    /// Domain mode: the running colour's work, waited out before it is stopped or switched — nothing to ask on a first
    /// deploy, nor on a rollback (which starts <c>:previous</c> to get away from what runs).
    /// </summary>
    private Task<bool> WaitOutColourWorkAsync(
        string host, string slug, string domain, IReadOnlyList<string> env, string tag, string? current, CancellationToken cancellationToken) =>
        string.IsNullOrEmpty(current) || !string.Equals(tag, CurrentTag, StringComparison.Ordinal)
            ? Task.FromResult(true)
            : WaitOutWorkAsync(host, slug, domain, env, $"{slug}-{current}", cancellationToken);

    // The running container's image by id — what it was started from, whatever its tag says now; null when none runs.
    private async Task<string?> RunningImageAsync(string host, string container, CancellationToken cancellationToken)
    {
        var answer = await Capture(BuildImageOfArguments(host, container), cancellationToken).ConfigureAwait(false);
        var image = answer.StandardOutput.Trim();
        return answer.ExitCode == 0 && image.Length > 0 ? image : null;
    }

    private async Task<WorkAnswer> AskBusyAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string image, CancellationToken cancellationToken)
    {
        var runtimeEnv = WriteEnvFile(slug, env);
        try
        {
            var answer = await Capture(BuildJobsBusyArguments(host, slug, domain, env, image, runtimeEnv), cancellationToken).ConfigureAwait(false);
            return WorkAnswer.Of(answer.ExitCode, answer.StandardOutput, answer.StandardError);
        }
        catch (TimeoutException)
        {
            // An image that started its server instead of answering: it knows no `rask jobs busy`.
            await Run(BuildRemoveArguments(host, JobsBusyContainer(slug)), cancellationToken).ConfigureAwait(false);
            return new WorkAnswer(BusyState.CannotSay, []);
        }
        finally
        {
            if (runtimeEnv is not null)
            {
                _fileSystem.TryDelete(runtimeEnv);
            }
        }
    }

    private bool Proceed(string slug, WorkAnswer last, bool waited)
    {
        switch (last.State)
        {
            case BusyState.CannotSay:
                Console.WriteLine($"  The running {slug} cannot say whether uninterruptible work runs (it has no `rask jobs busy`) — deploying as before.", ConsoleStyle.Dim);
                break;
            case BusyState.Busy or BusyState.Unknown:
                // Only --force gets here with work running.
                Console.WriteErrorLine($"  ! --force: deploying over {slug}'s uninterruptible work — it is cut:", ConsoleStyle.Warning);
                WriteLines(last);
                break;
            case BusyState.Free when waited:
                Console.WriteLine($"  {slug}'s uninterruptible work has ended — deploying.", ConsoleStyle.Success);
                break;
        }

        return true;
    }

    private bool Stuck(string slug, WorkAnswer last)
    {
        var what = last.State == BusyState.Unknown
            ? $"{slug} could not say whether uninterruptible work runs"
            : $"{slug}'s uninterruptible work still runs";
        Console.WriteErrorLine(
            $"{what} after {StopTimeout.Format(WorkWait)}: not deploying — nothing was stopped or switched, the running version keeps serving.",
            ConsoleStyle.Error);
        WriteLines(last);
        Console.WriteErrorLine(
            $"Deploy again once it has ended, wait longer (--wait-for-work 60, or \"{WorkWaitKey}\": \"1h\" in .rask/deploy.json), or cut it (--force).",
            ConsoleStyle.Error);
        return false;
    }

    private void SayWaiting(string slug, WorkAnswer answer)
    {
        Console.WriteLine(
            answer.State == BusyState.Unknown
                ? $"  {slug} could not say whether uninterruptible work runs — asking again (up to {StopTimeout.Format(WorkWait)}):"
                : $"  Waiting for {slug}'s uninterruptible work to end before it is stopped (up to {StopTimeout.Format(WorkWait)}):",
            ConsoleStyle.Warning);
        foreach (var line in answer.Lines)
        {
            Console.WriteLine($"    {line}", ConsoleStyle.Dim);
        }
    }

    private void WriteLines(WorkAnswer answer)
    {
        foreach (var line in answer.Lines)
        {
            Console.WriteErrorLine($"    {line}", ConsoleStyle.Dim);
        }
    }

    /// <summary>Reads <c>--wait-for-work</c> (or <c>"waitForWork"</c>) and <c>--force</c>: bare minutes, or a duration like <c>"1h"</c>.</summary>
    private int? ResolveWorkWait(DeployPlan plan)
    {
        ForceOverWork = plan.Parsed.HasFlag("force");
        var flag = plan.Parsed.Option("wait-for-work");
        if ((flag ?? plan.Config.WaitForWork) is not { } text)
        {
            WorkWait = DefaultWorkWait;
            return null;
        }

        if (!TryParseWorkWait(flag is null ? WorkWaitKey : "--wait-for-work", text, out var wait, out var error))
        {
            return Fail(flag is null ? $"{Path.Combine(".rask", "deploy.json")}: {error}" : error!);
        }

        WorkWait = wait;
        return null;
    }

    /// <summary>A wait as written: whole minutes (<c>30</c>), or a duration (<c>"90s"</c>, <c>"1h30m"</c>), up to a day.</summary>
    internal static bool TryParseWorkWait(string key, string text, out TimeSpan wait, out string? error)
    {
        if (int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var minutes))
        {
            text = $"{minutes}m";
        }

        return StopTimeout.TryParse(key, text, TimeSpan.Zero, MaximumWorkWait, out wait, out error);
    }

    /// <summary>What the running version said of its uninterruptible work.</summary>
    internal enum BusyState
    {
        /// <summary>None runs.</summary>
        Free,

        /// <summary>Some runs: the lines say which.</summary>
        Busy,

        /// <summary>It failed to read its jobs (the database, say): never taken for none.</summary>
        Unknown,

        /// <summary>It has no <c>rask jobs busy</c>: an app from before it, which marks nothing.</summary>
        CannotSay,
    }

    /// <summary>The state, and the lines that go with it — the jobs running, or why it could not tell.</summary>
    internal readonly record struct WorkAnswer(BusyState State, IReadOnlyList<string> Lines)
    {
        /// <summary>Reads a <c>rask jobs busy</c> answer: 0 none, 3 the lines run, 2 a command it does not know, else unknown.</summary>
        public static WorkAnswer Of(int exitCode, string output, string error) => exitCode switch
        {
            0 => new WorkAnswer(BusyState.Free, []),
            BusyExitCode => new WorkAnswer(BusyState.Busy, LinesOf(output)),
            UsageExitCode => new WorkAnswer(BusyState.CannotSay, []),
            _ => new WorkAnswer(BusyState.Unknown, LinesOf(error) is { Length: > 0 } said ? said : [$"exit code {exitCode}"]),
        };

        private static string[] LinesOf(string text) =>
            text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
