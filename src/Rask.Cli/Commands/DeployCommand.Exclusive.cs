using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

internal sealed partial class DeployCommand
{
    /// <summary>What ends the line of an exclusive migration in <c>rask db pending</c>'s answer (Rask.Server's AppCommand).</summary>
    internal const string ExclusiveMark = " exclusive";

    /// <summary>
    ///     The new image's pending migrations that no older version of the app may run beside — one that rewrites what the
    ///     rows hold, such as Rask's time-ordered Guid rewrite on SQL Server. Empty when there is none; null — said why —
    ///     when the image could not answer (a database it cannot reach, a host that ignores <c>rask …</c> commands, a Rask
    ///     from before <c>rask db pending</c>). The deploy then stops before it starts anything: it never falls back to
    ///     running both side by side, which is how an exclusive migration came to run beside the version whose rows it rewrites.
    /// </summary>
    private async Task<IReadOnlyList<string>?> ExclusiveMigrationsAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, CancellationToken cancellationToken)
    {
        var runtimeEnv = WriteEnvFile(slug, env);
        try
        {
            var answer = await Capture(BuildPendingMigrationsArguments(host, slug, domain, env, tag, runtimeEnv), cancellationToken).ConfigureAwait(false);
            if (answer.ExitCode == 0)
            {
                return ExclusiveIn(answer.StandardOutput);
            }

            SayPendingUnanswered(slug, PendingFailure(answer));
            return null;
        }
        catch (TimeoutException)
        {
            // An image that started its server instead of answering: a host that does not run `rask …` commands.
            await Run(BuildRemoveArguments(host, PendingMigrationsContainer(slug)), cancellationToken).ConfigureAwait(false);
            SayPendingUnanswered(slug, StartedInsteadOfAnswering);
            return null;
        }
        finally
        {
            if (runtimeEnv is not null)
            {
                _fileSystem.TryDelete(runtimeEnv);
            }
        }
    }

    private const string StartedInsteadOfAnswering =
        "it started its server instead of answering — a host that does not run `rask …` commands (a hand-wired host on a "
        + "Rask from before they reached it). Bring the app to the current Rask and deploy again.";

    /// <summary>Why the new image's <c>rask db pending</c> gave no usable answer, from its exit code and what it wrote.</summary>
    internal static string PendingFailure(ProcessResult answer)
    {
        var said = string.Join(" ", LastLines(answer.StandardError.Trim().Length > 0 ? answer.StandardError : answer.StandardOutput, 6));
        var why = answer.ExitCode == UsageExitCode
            ? "it does not know `rask db pending` (a Rask from before it). Bring the app to the current Rask and deploy again."
            : $"it exited {answer.ExitCode}. Check that the box reaches the app's database with the environment this deploy passes.";
        return said.Length > 0 ? $"{why} It said: {said}" : why;
    }

    private static IEnumerable<string> LastLines(string text, int count) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(count);

    /// <summary>
    ///     The exclusive migrations the new image would run, said as the reason <paramref name="running" /> stops first;
    ///     null when the image could not say (said), and the deploy stops there.
    /// </summary>
    private async Task<IReadOnlyList<string>?> StoppingForExclusiveAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, string running, CancellationToken cancellationToken)
    {
        var exclusive = await ExclusiveMigrationsAsync(host, slug, domain, env, tag, cancellationToken).ConfigureAwait(false);
        if (exclusive is { Count: > 0 })
        {
            SayStoppingForExclusive(running, exclusive);
        }

        return exclusive;
    }

    /// <summary>
    ///     Domain mode: when the new image would run an exclusive migration, the old colour is stopped before the new one
    ///     starts, instead of after traffic moved to it. Nothing to ask on a first deploy, with no old colour; null when the
    ///     image could not say, and nothing was stopped.
    /// </summary>
    private async Task<IReadOnlyList<string>?> StopForExclusiveAsync(
        string host, string slug, string domain, IReadOnlyList<string> env, string tag, string? current, string newContainer,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(current))
        {
            return [];
        }

        var exclusive = await StoppingForExclusiveAsync(host, slug, domain, env, tag, $"{slug}-{current}", cancellationToken).ConfigureAwait(false);
        if (exclusive is { Count: > 0 })
        {
            await RetireOldColorsAsync(host, slug, newContainer, cancellationToken).ConfigureAwait(false);
        }

        return exclusive;
    }

    /// <summary>A start that failed after an exclusive migration: said, and not rolled back.</summary>
    private Task<int> StayDown(string slug, IReadOnlyList<string> exclusive, string? reason)
    {
        if (reason is not null)
        {
            Console.WriteErrorLine(reason, ConsoleStyle.Error);
        }

        SayNothingServesAfterExclusive(slug, exclusive);
        return Task.FromResult(1);
    }

    /// <summary>The ids of the lines of <c>rask db pending</c>'s answer that end in <see cref="ExclusiveMark" />.</summary>
    internal static IReadOnlyList<string> ExclusiveIn(string pending) =>
    [
        .. pending.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(static line => line.EndsWith(ExclusiveMark, StringComparison.Ordinal))
            .Select(static line => line[..^ExclusiveMark.Length]),
    ];

    /// <summary>Why <paramref name="running" /> is stopped before the new version starts, said before it is.</summary>
    private void SayStoppingForExclusive(string running, IReadOnlyList<string> exclusive) =>
        Console.WriteErrorLine(
            $"  ! Stopping {running}: {string.Join(", ", exclusive)} must run alone — it rewrites what the rows hold, so the "
            + "running version would misread them once it ran. It is stopped first and the new version started after it "
            + "(stop-then-start, not side by side); the app is down until the new version is healthy.",
            ConsoleStyle.Warning);

    /// <summary>Why the deploy stops before anything starts: the new image could not say what it would migrate.</summary>
    private void SayPendingUnanswered(string slug, string why) =>
        Console.WriteErrorLine(
            $"Could not ask the new image of {slug} which migrations are pending (`rask db pending`): {why} Not deploying — "
            + $"nothing was stopped or started, the running {slug} keeps serving. Without the answer the deploy cannot tell "
            + "whether a migration must run with the old version stopped.",
            ConsoleStyle.Error);

    /// <summary>What a failed start after an exclusive migration leaves: nothing to fall back on.</summary>
    private void SayNothingServesAfterExclusive(string slug, IReadOnlyList<string> exclusive) =>
        Console.WriteErrorLine(
            $"The previous version of {slug} was stopped for {string.Join(", ", exclusive)}, so nothing serves it now. It is not "
            + "brought back: if the migration ran, the old code would misread the rewritten rows. Fix the new version and deploy again.",
            ConsoleStyle.Error);
}
