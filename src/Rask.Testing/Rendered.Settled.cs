using System.Diagnostics;
using Rask.Core.Live;

namespace Rask.Testing;

// The in-process twin of Rask.Testing.Playwright's page.Settled(): wait until nothing the page started is still out.
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The page's quiescence scope holds no resource: disposing it only clears its list and stops it collecting, "
                    + "and it must collect for as long as the page lives. A disposable Rendered would ask every test for a "
                    + "using that frees nothing.")]
public partial class Rendered
{
    // What every walk of this page started, from its constructor's on: the hooks still running and the reads still out.
    // Never disposed: it lives as long as the page, and nothing it holds outlives a test.
    private readonly QuiescenceScope _work = new();

    // The work a Settled that ran out of time gave up on, with what it said about it: the next Settled waits for it
    // first, so a late repaint is not lost to the snapshot that handed it out.
    private GivenUp? _givenUp;

    /// <summary>
    ///     Waits until the page has settled: every <c>OnMount</c>/<c>OnUpdated</c> still running and every query read still
    ///     out has come back, and the page has rendered what it brought — <c>await page.Settled();</c>, then assert on
    ///     <see cref="Html" /> with nothing left on its way.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The in-process twin of Rask.Testing.Playwright's <c>page.Settled()</c>, and the waves a server's first response
    ///         takes: wait for what the last render started, render again, and repeat until a render starts nothing. A
    ///         component the data mounts starts work of its own, and that is waited for too. A render something asked for
    ///         in between — a hook's <c>StateHasChanged</c>, a published event's — is made before it returns.
    ///     </para>
    ///     <para>
    ///         A page that starts no work is settled at once: the task returned has already completed. Work an
    ///         <c>OnRendered</c> or <c>OnFirstRender</c> awaits is not waited for — a server render does not wait for it
    ///         either — and neither is the app's own timer or a task it starts and does not hand to the page.
    ///     </para>
    /// </remarks>
    /// <param name="timeout">How long to wait in all; <see cref="Patience" /> (5 s) when null.</param>
    /// <returns>A task that completes once the page has settled.</returns>
    /// <exception cref="PageException">
    ///     The page was still waiting when <paramref name="timeout" /> ran out; the message names the work — <c>Report
    ///     (OnMount or OnUpdated)</c>, <c>Rows (a Query read)</c>.
    /// </exception>
    public Task Settled(TimeSpan? timeout = null)
    {
        if (timeout < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "A page cannot be waited for less than no time.");
        }

        return Settling(timeout ?? Patience);
    }

    private async Task Settling(TimeSpan budget)
    {
        // Elapsed time, not a moment: the monotonic Stopwatch, which no clock change or Clock.Fake moves.
        var started = Stopwatch.GetTimestamp();

        // The renders made in a row for nothing but the page asking: what tells a loop from a budget that ran out.
        var asked = 0;
        while (true)
        {
            if (Interlocked.Exchange(ref _givenUp, null) is { } givenUp)
            {
                await Waited(givenUp.Batch, givenUp.Stalled, budget, started).ConfigureAwait(false);
                asked = 0;
            }
            else if (_work.TrySnapshotPending(out var batch))
            {
                await Waited(batch, stalled: null, budget, started).ConfigureAwait(false);
                asked = 0;
            }
            else if (!RenderAsked())
            {
                return;
            }
            else if (Stopwatch.GetElapsedTime(started) >= budget)
            {
                throw new PageException(OutOfTime.Say(Seconds(budget), asked));
            }
            else
            {
                asked++;
            }

            RenderNow(publishOnly: true);
        }
    }

    // Waits for one wave's work. When the budget runs out first it throws, and keeps the work for the next Settled.
    private async Task Waited(Task[] batch, StalledWork? stalled, TimeSpan budget, long started)
    {
        var remaining = budget - Stopwatch.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero && await Within(batch, remaining).ConfigureAwait(false))
        {
            return;
        }

        if (stalled is null)
        {
            _work.MarkTimedOut(batch);
            stalled = _work.Stalled!;
        }

        Volatile.Write(ref _givenUp, new GivenUp(batch, stalled));
        throw new PageException(
            $"The page did not settle within {Seconds(budget)}: still waiting for {string.Join(", ", stalled.Describe())}.");
    }

    // The batch's tasks never fault (QuiescenceScope wraps each), so the wait ends only in time or in its timeout.
    private static async Task<bool> Within(Task[] batch, TimeSpan remaining)
    {
        try
        {
            await Task.WhenAll(batch).WaitAsync(remaining).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private bool RenderAsked()
    {
        lock (_renderLock)
        {
            return _renderRequested || _navigations.Count > 0;
        }
    }

    private sealed record GivenUp(Task[] Batch, StalledWork Stalled);
}
