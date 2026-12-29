using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Wire;

namespace Rask.Core.Querying;

/// <summary>
///     What every command does, whatever it takes and returns: one run at a time for each argument, and the state of the
///     last one to begin, each telling the components that read it when it moves.
/// </summary>
internal sealed class CommandRuns
{
    private readonly Lock _gate = new();
    private readonly QueryReaders _readers = new();
    private readonly Dictionary<object, CommandRun> _running = [];
    private object _state = Idle.Instance;

    // The run the state tells of; null once it was reset.
    private CommandRun? _last;

    /// <summary>The case the last run to begin is in: an <see cref="Idle" />, what it was handed for running and done, a <see cref="Refused" /> or a <see cref="Faulted" />.</summary>
    internal object State
    {
        get
        {
            _readers.Observe();
            return Volatile.Read(ref _state);
        }
    }

    internal bool IsRunning(object argument)
    {
        _readers.Observe();
        lock (_gate)
        {
            return _running.ContainsKey(argument);
        }
    }

    /// <summary>
    ///     Runs <paramref name="run" /> for <paramref name="argument" />, or joins the run for it already on its way. A failure is
    ///     kept in the state and thrown on: the handler that ran it answers it as any handler's — a refusal's sentence in a
    ///     toast, a fault in the fault toast.
    /// </summary>
    /// <param name="argument">What the run is about.</param>
    /// <param name="running">The case it is in until it ends.</param>
    /// <param name="run">The write.</param>
    /// <param name="done">The case its answer makes.</param>
    internal Task<TResult> Run<TResult>(object argument, object running, Func<Task<TResult>> run, Func<TResult, object> done)
    {
        CommandRun<TResult> mine;
        lock (_gate)
        {
            if (_running.TryGetValue(argument, out var going))
            {
                // Joined, neither would ever end.
                if (going.IsAround())
                {
                    throw new InvalidOperationException(
                        "A command runs itself for the argument it is running for: from the code it runs or from what follows it in "
                        + "OnSuccess. Repeat the work inside the command's own lambda.");
                }

                return ((CommandRun<TResult>)going).Joined();
            }

            mine = new CommandRun<TResult>();
            _running.Add(argument, mine);
            (_last, _state) = (mine, running);
        }

        _readers.RenderAll();
        var ending = Ran(argument, mine, run, done);
        mine.Began(ending);
        return ending;
    }

    internal void Reset()
    {
        lock (_gate)
        {
            (_last, _state) = (null, Idle.Instance);
        }

        _readers.RenderAll();
    }

    private async Task<TResult> Ran<TResult>(object argument, CommandRun<TResult> mine, Func<Task<TResult>> run, Func<TResult, object> done)
    {
        mine.Enter();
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
            mine.Outcome = done(result);
            return result;
        }
        catch (Exception error) when (Noted(mine, error))
        {
            throw;
        }
        finally
        {
            lock (_gate)
            {
                _running.Remove(argument);
                if (ReferenceEquals(_last, mine))
                {
                    _state = mine.Outcome;
                }
            }

            linked?.Dispose();
            _readers.RenderAll();
        }
    }

    // Noted in the filter, before the stack unwinds; never caught.
    private static bool Noted(CommandRun mine, Exception error)
    {
        mine.Outcome = OutcomeOf(error);
        return false;
    }

    // A command called off has not failed.
    private static object OutcomeOf(Exception error)
    {
        if (error is OperationCanceledException)
        {
            return Idle.Instance;
        }

        return Refusal.Find(error) is { } failures
            ? new Refused(failures, RefusalSentences.Of(error) ?? Refusal.Sentence(failures))
            : new Faulted(error);
    }
}
