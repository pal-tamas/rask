using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

internal sealed partial class DeployCommand
{
    /// <summary>
    ///     The new image's pending migrations, and which of them no older version of the app may run beside — one that
    ///     rewrites what the rows hold, such as Rask's time-ordered Guid rewrite on SQL Server. Null — said why, when
    ///     <paramref name="sayUnanswered" /> — when the image could not answer (a database it cannot reach, a host that ignores
    ///     <c>rask …</c> commands, a Rask from before <c>rask db pending</c>). The deploy then stops before it starts anything:
    ///     it never falls back to running both side by side, which is how an exclusive migration came to run beside the
    ///     version whose rows it rewrites.
    /// </summary>
    private async Task<PendingMigrations?> PendingMigrationsAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, CancellationToken cancellationToken, bool sayUnanswered = true)
    {
        var runtimeEnv = WriteEnvFile(slug, env);
        try
        {
            var answer = await Capture(BuildPendingMigrationsArguments(host, slug, domain, env, tag, runtimeEnv), cancellationToken).ConfigureAwait(false);
            if (answer.ExitCode == 0)
            {
                return PendingMigrations.Parse(answer.StandardOutput);
            }

            if (PredatesTheProbe(answer))
            {
                SayPredatesTheProbe(slug, "its Rask answers `rask db pending` with \"Unknown command\"");
                return PendingMigrations.None;
            }

            if (sayUnanswered)
            {
                SayPendingUnanswered(slug, PendingFailure(answer));
            }

            return null;
        }
        catch (TimeoutException)
        {
            // No answer in time. Its log tells an image that started its server instead — a Rask from before `rask …`
            // commands, so from before any exclusive migration — from one that hangs on its database, which must stop the deploy.
            var container = PendingMigrationsContainer(slug);
            var log = await Capture(BuildLogsArguments(host, container, tail: "200"), cancellationToken).ConfigureAwait(false);
            await Run(BuildRemoveArguments(host, container), cancellationToken).ConfigureAwait(false);
            if (StartedItsServer(log.StandardOutput + "\n" + log.StandardError))
            {
                SayPredatesTheProbe(slug, "it started its server instead of answering `rask db pending`");
                return PendingMigrations.None;
            }

            if (sayUnanswered)
            {
                SayPendingUnanswered(slug, StartedInsteadOfAnswering);
            }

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
        "it gave no answer in time, and did not start its server either — most likely it cannot reach its database. Check "
        + "that the box reaches the app's database with the environment this deploy passes.";

    /// <summary>
    ///     Whether the image's own answer says its Rask predates <c>rask db pending</c> — its command line knows <c>rask …</c>
    ///     commands but not this one. Such a Rask has no exclusive migration to run (they came with the probe), so the
    ///     deploy goes on as it did before the probe; a rollback, or a deploy of an older app with a newer CLI, never deadlocks.
    ///     A failure of the probe itself (exit 1: the database could not be read) is never this.
    /// </summary>
    internal static bool PredatesTheProbe(ProcessResult answer) =>
        answer.ExitCode == UsageExitCode
        && (answer.StandardError + answer.StandardOutput).Contains("Unknown command 'rask db pending'", StringComparison.Ordinal);

    /// <summary>Whether a one-off's log shows the web server started — an image whose Rask runs no <c>rask …</c> commands.</summary>
    internal static bool StartedItsServer(string log) =>
        log.Contains("Now listening on", StringComparison.Ordinal) || log.Contains("Application started", StringComparison.Ordinal);

    /// <summary>Why the deploy goes on without the pending question: the image's Rask is older than it.</summary>
    private void SayPredatesTheProbe(string slug, string evidence) =>
        Console.WriteErrorLine(
            $"  ! The new image of {slug} predates `rask db pending` ({evidence}) — a Rask from before exclusive migrations, "
            + "so none can be pending. Deploying as before: it migrates as it starts.",
            ConsoleStyle.Warning);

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

    /// <summary>Why <paramref name="running" /> is stopped before the new version starts, said before it is.</summary>
    private void SayStoppingForExclusive(string running, IReadOnlyList<string> exclusive) =>
        Console.WriteErrorLine(
            $"  ! Stopping {running}: {string.Join(", ", exclusive)} must run alone — it rewrites what the rows hold, so the "
            + "running version would misread them once it ran. It is stopped (and kept) first, the migration runs as its own "
            + "step, and the new version starts after it (stop-then-start, not side by side); the app is down until the new "
            + "version is healthy. Should the migration fail before it commits, the stopped version is started again.",
            ConsoleStyle.Warning);

    /// <summary>Why the deploy stops before anything starts: the new image could not say what it would migrate.</summary>
    private void SayPendingUnanswered(string slug, string why) =>
        Console.WriteErrorLine(
            $"Could not ask the new image of {slug} which migrations are pending (`rask db pending`): {why} Not deploying — "
            + $"nothing was stopped or started, the running {slug} keeps serving. Without the answer the deploy cannot tell "
            + "whether a migration must run with the old version stopped.",
            ConsoleStyle.Error);
}
