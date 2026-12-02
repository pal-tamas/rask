using System.ComponentModel;

namespace Rask.Core.Shutdown;

/// <summary>
///     One call to an <see cref="UninterruptibleAttribute" /> method, counted as running until it is disposed. Machinery:
///     what <see cref="UninterruptibleCalls.Begin" /> hands the interceptor the build writes.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class UninterruptibleCall : IDisposable
{
    private readonly UninterruptibleCalls _calls;
    private readonly long _id;
    private int _ended;

    internal UninterruptibleCall(UninterruptibleCalls calls, long id) => (_calls, _id) = (calls, id);

    /// <summary>Ends the call: a stopping host no longer waits for it. Once; a second time does nothing.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) == 0)
        {
            _calls.End(_id);
        }
    }
}
