using System.Diagnostics;

namespace Rask.Dashboard.Pages;

/// <summary>
/// A panel that re-reads itself on a timer while it is on screen.
/// <para>
/// Four things here are load-bearing, and all four exist because the dashboard reads the same database the
/// processors are writing to:
/// </para>
/// <list type="number">
///   <item>
///     <b>The loop is fire-and-forget.</b> <see cref="OnMount" /> awaits only the first read; awaiting
///     the loop itself would never return and the page would never mount.
///   </item>
///   <item>
///     <b>Compare before re-rendering.</b> <see cref="Load" /> returns a value compared with the
///     previous one, so an unchanged reading produces no <c>StateHasChanged</c> — an idle system generates
///     no diff and no WebSocket traffic at all.
///   </item>
///   <item>
///     <b>The loop is bounded.</b> After <see cref="OpsOptions.MaxPollDuration" /> the panel parks
///     and offers a Resume button. Every open tab is a reader competing for the write lock, and a dashboard
///     left open on a wall display would otherwise poll forever.
///   </item>
///   <item>
///     <b>No <c>ConfigureAwait(false)</c>.</b> Every await comes back to the page, so a repaint never draws
///     the counts of one reading over the rows of another (RASK384). Coming back draws nothing by itself here
///     (<see cref="RedrawnAfterAwaits" />): a reading of several awaits, each drawn, redrew an unchanged page
///     at every poll.
///   </item>
/// </list>
/// </summary>
public abstract partial class PollingPanel : Component
{
    private object? _previous;
    private bool _running;

    /// <summary>The dashboard options. Inject them and return them.</summary>
    protected abstract OpsOptions Options { get; }

    internal override bool RedrawnAfterAwaits => false;

    /// <summary>
    /// Reads the panel's data into fields and returns a value used purely for change detection — return a
    /// value type or record whose equality means "the screen would look the same".
    /// </summary>
    protected abstract Task<object?> Load(CancellationToken cancellationToken);

    /// <summary><c>true</c> once the loop has stopped and the Resume affordance should show.</summary>
    protected bool IsParked { get; private set; }

    /// <summary><c>true</c> until the first read completes, so the panel can show a placeholder.</summary>
    protected bool IsLoading { get; private set; } = true;

    /// <summary>The most recent read that failed, if the last one did.</summary>
    protected string? LoadError { get; private set; }

    /// <inheritdoc />
    protected override async Task OnMount()
    {
        // Captured here, in a lifecycle hook, where CancellationToken is the component's LIFETIME token —
        // read inside a handler dispatch it would also carry that dispatch's timeout, which would kill the
        // loop early. It is cancelled when the component leaves the tree, so no teardown code is needed.
        var lifetime = CancellationToken;

        await ReadAsync(lifetime);
        IsLoading = false;
        StateHasChanged();
        Start(lifetime);
    }

    /// <summary>Restarts the loop after it parked.</summary>
    protected Task Resume()
    {
        if (IsParked)
        {
            IsParked = false;
            Start(CancellationToken);
        }

        return Task.CompletedTask;
    }

    private void Start(CancellationToken cancellationToken)
    {
        if (_running || Options.RefreshInterval <= TimeSpan.Zero)
        {
            return;
        }

        _running = true;
        _ = PollAsync(cancellationToken);
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        // Elapsed time, on the monotonic Stopwatch: no clock change (or Clock.Fake) parks the panel early or late.
        var started = Stopwatch.GetTimestamp();

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(Options.RefreshInterval, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (!await ReadAsync(cancellationToken))
                {
                    return; // cancelled mid-read: the component is gone
                }

                if (Options.MaxPollDuration > TimeSpan.Zero && Stopwatch.GetElapsedTime(started) >= Options.MaxPollDuration)
                {
                    IsParked = true;
                    StateHasChanged();
                    return;
                }
            }
        }
        finally
        {
            _running = false;
        }
    }

    // Returns false only when the component is going away. A query that throws is shown in the panel
    // rather than silently ending the loop: a dashboard that quietly stops updating is worse than one
    // that says it couldn't read.
    private async Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        object? current;
        string? error;
        try
        {
            current = await Load(cancellationToken);
            error = null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
#pragma warning disable CA1031 // A failed read must not tear the panel down — surface it and keep polling.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            current = null;
            error = ex.Message;
        }

        // The error is part of what's on screen, so it joins the comparison — otherwise a database that
        // stays down would re-render identical content on every tick. Equals(null, null) is true, so a
        // panel whose battery isn't present settles after the first read and then stays silent.
        var reading = (current, error);
        if (Equals(_previous, reading))
        {
            return true;
        }

        _previous = reading;
        LoadError = error;
        StateHasChanged();
        return true;
    }
}
