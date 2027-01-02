using Rask.Core.Live;

namespace Rask.Server.JSInterop;

/// <summary>What a session's page was asked and has not answered: ended with the session, since nobody answers then.</summary>
internal sealed class AskedOfThePage
{
    private readonly Lock _gate = new();
    private HashSet<long>? _waiting;
    private bool _ended;

    /// <summary>Notes call <paramref name="taskId" />.</summary>
    /// <returns>Whether the page can still be asked; false once the session is being ended.</returns>
    public bool Ask(long taskId)
    {
        lock (_gate)
        {
            if (!_ended)
            {
                (_waiting ??= []).Add(taskId);
            }

            return !_ended;
        }
    }

    /// <summary>The browser has answered call <paramref name="taskId" />, or it never left.</summary>
    public void Answered(long taskId)
    {
        lock (_gate)
        {
            _waiting?.Remove(taskId);
        }
    }

    /// <summary>The page can be asked again: a form that ran with no browser behind it is over, and its page may still get one.</summary>
    public void Again()
    {
        lock (_gate)
        {
            _ended = false;
        }
    }

    /// <summary>
    ///     Ends every call still waited for, and refuses any after. Left open, an <c>OnUnmount</c> that awaited one held the
    ///     session, its scope and the host's shutdown for good.
    /// </summary>
    public void End(Func<RaskJSRuntime?> runtime)
    {
        long[] left;
        lock (_gate)
        {
            _ended = true;
            left = [.. _waiting ?? []];
            _waiting = null;
        }

        // Outside the lock: whoever waited goes on here, and may ask something more.
        if (left.Length > 0 && runtime() is { } js)
        {
            LiveJsInvokeQueue.Fail(js, [.. left.Select(static taskId => new PendingJsInvoke(taskId, "", null, 0, 0))], PageGone.Told);
        }
    }
}
