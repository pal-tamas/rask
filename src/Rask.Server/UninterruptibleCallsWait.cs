using System.Globalization;
using Rask.Core.Diagnostics;
using Rask.Core.Shutdown;
using Rask.Hosting.Shared;

namespace Rask.Server;

/// <summary>
///     What a stopping host does about the <c>[Uninterruptible]</c> calls it is running: waits for them within a budget,
///     and says what it waits for — the line <c>rask deploy</c> reads off the container's log while it stops it
///     (Rask.Cli's <c>StopProgress</c>; keep the wording in step).
/// </summary>
internal sealed class UninterruptibleCallsWait(UninterruptibleCalls calls)
{
    private const string Category = "Rask.Shutdown";

    /// <summary>How often a wait says again what it still waits for. Shortened in tests.</summary>
    public TimeSpan ReportEvery { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Waits until no call runs or <paramref name="budget" /> is spent, without a word. Never throws.</summary>
    public async Task Quietly(CancellationToken budget)
    {
        try
        {
            await calls.WhenIdle().WaitAsync(budget).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Spent: what still runs is said by the wait that owns the host's budget.
        }
    }

    /// <summary>
    ///     Waits until no call runs, saying which run every <see cref="ReportEvery" />; when <paramref name="budget" /> is
    ///     spent first, says what is cut and returns. Never throws.
    /// </summary>
    public async Task Saying(CancellationToken budget)
    {
        while (calls.Count > 0)
        {
            Say(RaskLogLevel.Information, static (count, running) => string.Create(
                CultureInfo.InvariantCulture, $"Stopping: waiting for {count} uninterruptible call(s) to finish: {running}"));
            try
            {
                await calls.WhenIdle().WaitAsync(ReportEvery, budget).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // Still running: say so again.
            }
            catch (OperationCanceledException)
            {
                Say(
                    RaskLogLevel.Warning,
                    static (count, running) => string.Create(
                        CultureInfo.InvariantCulture,
                        $"Stopping: the shutdown budget ran out with {count} uninterruptible call(s) still running: {running}. They are cut when the process exits; raise HostOptions.ShutdownTimeout (\"stopTimeout\" in .rask/deploy.json) if they need longer."));
                return;
            }
        }
    }

    private void Say(RaskLogLevel level, Func<int, string, string> message)
    {
        var running = calls.Snapshot();
        if (running.Count == 0)
        {
            return;
        }

        var described = string.Join(", ", running.Select(call => $"{call.Method} ({StopElapsed.Compact(call.Running)})"));
        RaskDiagnostics.Report(level, Category, message(running.Count, described));
    }
}
