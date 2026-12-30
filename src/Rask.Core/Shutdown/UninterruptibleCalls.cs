using System.ComponentModel;

namespace Rask.Core.Shutdown;

/// <summary>
///     The calls to <see cref="UninterruptibleAttribute" /> methods running now: what a stopping host waits for before
///     it lets go of its sessions and services. Machinery — the interceptor the build writes around a call to a marked
///     method begins one here; mark the method instead of calling this.
/// </summary>
/// <remarks>
///     A call is counted in the one of the work it runs in — the <see cref="UninterruptibleCalls" /> its services name —
///     so a host waits for its own calls and not for another host's in the same process. A host names the process's
///     (<see cref="Process" />) unless it is handed its own, and a call made outside any work — a timer's — is counted
///     there too, so the host that waits on the process's waits for it.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class UninterruptibleCalls
{
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly Dictionary<long, Started> _running = [];
    private TaskCompletionSource? _idle;
    private long _last;

    internal UninterruptibleCalls(TimeProvider clock) => _clock = clock;

    /// <summary>The process's own, which every interceptor begins its calls in.</summary>
    internal static UninterruptibleCalls Process { get; } = new(TimeProvider.System);

    /// <summary>How many calls run now.</summary>
    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _running.Count;
            }
        }
    }

    /// <summary>Counts a call to <paramref name="method" /> as running until the call handed back is disposed.</summary>
    /// <param name="method">The method as a stopping host names it: <c>PrinterWork.Reset</c>.</param>
    /// <returns>The call, to dispose when the method has returned (or its task has ended).</returns>
    public static UninterruptibleCall Begin(string method) => Of(Ambient.Services).Enter(method);

    /// <summary>The calls of the work <paramref name="services" /> belong to: its host's, else the process's.</summary>
    internal static UninterruptibleCalls Of(IServiceProvider? services) =>
        services?.GetService(typeof(UninterruptibleCalls)) as UninterruptibleCalls ?? Process;

    /// <summary>Counts a call to <paramref name="method" /> as running here until the call handed back is disposed.</summary>
    internal UninterruptibleCall Enter(string method)
    {
        ArgumentNullException.ThrowIfNull(method);
        lock (_gate)
        {
            var id = ++_last;
            _running.Add(id, new Started(method, _clock.GetTimestamp()));
            return new UninterruptibleCall(this, id);
        }
    }

    /// <summary>Completes once no call runs — at once when none does. Wait on it with a budget: it has none of its own.</summary>
    internal Task WhenIdle()
    {
        lock (_gate)
        {
            return _running.Count == 0
                ? Task.CompletedTask
                : (_idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
    }

    /// <summary>Each call running now, the earliest first: its method and how long it has run.</summary>
    internal IReadOnlyList<(string Method, TimeSpan Running)> Snapshot()
    {
        lock (_gate)
        {
            return [.. _running.OrderBy(each => each.Key).Select(each => (each.Value.Method, _clock.GetElapsedTime(each.Value.At)))];
        }
    }

    /// <summary>Counts the call <paramref name="id" /> out; the last one out completes <see cref="WhenIdle" />.</summary>
    internal void End(long id)
    {
        TaskCompletionSource? idle = null;
        lock (_gate)
        {
            if (_running.Remove(id) && _running.Count == 0)
            {
                (idle, _idle) = (_idle, null);
            }
        }

        idle?.TrySetResult();
    }

    private readonly record struct Started(string Method, long At);
}
