using Rask.Core.Live;

namespace Rask.Core.Querying;

/// <summary>
///     What every command shows, whatever it takes and returns: the sends in flight (by argument, for a button per
///     row), the last failure and the last result, each telling the components that read it when it moves.
/// </summary>
internal sealed class CommandState
{
    private readonly Lock _gate = new();
    private readonly QueryReaders _readers = new();
    private readonly Dictionary<object, int> _pending = [];
    private Exception? _error;
    private object? _data;

    internal bool IsPending
    {
        get
        {
            _readers.Observe();
            lock (_gate)
            {
                return _pending.Count > 0;
            }
        }
    }

    internal bool IsPendingFor(object argument)
    {
        _readers.Observe();
        lock (_gate)
        {
            return _pending.ContainsKey(argument);
        }
    }

    internal Exception? Error
    {
        get
        {
            _readers.Observe();
            return _error;
        }
    }

    internal object? Data
    {
        get
        {
            _readers.Observe();
            return _data;
        }
    }

    /// <summary>
    ///     Runs <paramref name="run" />, pending for <paramref name="argument" /> until it ends. A failure is kept on
    ///     <see cref="Error" /> and thrown on: the handler that sent it answers it as any handler's — a refusal's sentence
    ///     in a toast, a fault in the fault toast.
    /// </summary>
    internal async Task<TResult> Send<TResult>(object argument, Func<Task<TResult>> run)
    {
        lock (_gate)
        {
            _pending[argument] = _pending.GetValueOrDefault(argument) + 1;
            _error = null;
        }

        _readers.RenderAll();
        var (linked, token) = CommandToken.Start();
        try
        {
            Task<TResult> sending;
            using (Ambient.Enter(token))
            {
                sending = run();
            }

            // A hook's services are its event's for a grace after its component has left, and a tab closed keeps its
            // session for one: a command sent keeps both to its end.
            (Ambient.Services as EventServices)?.Keep(sending);
            var result = await sending.ConfigureAwait(false);

            _data = result;
            return result;
        }
        catch (Exception error) when (Kept(error))
        {
            throw;
        }
        finally
        {
            lock (_gate)
            {
                if (_pending[argument] == 1)
                {
                    _pending.Remove(argument);
                }
                else
                {
                    _pending[argument]--;
                }
            }

            linked?.Dispose();
            _readers.RenderAll();
        }
    }

    internal void Reset()
    {
        _error = null;
        _data = null;
        _readers.RenderAll();
    }

    // Kept in the filter, before the stack unwinds; never caught.
    // A command called off has not failed.
    private bool Kept(Exception error)
    {
        _error = error is OperationCanceledException ? null : error;
        return false;
    }
}
