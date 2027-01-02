namespace Rask.Data;

/// <summary>One row's opener in <c>X.Create(rows)</c> (<see cref="RowTurn" />), making a <typeparamref name="TAggregate" />.</summary>
/// <typeparam name="TAggregate">The aggregate the opener makes.</typeparam>
/// <param name="saveAlone">Saves the one aggregate of an opener that cannot wait for the others.</param>
internal sealed class RowTurn<TAggregate>(Func<TAggregate, Task> saveAlone) : RowTurn
    where TAggregate : class, IAggregate
{
    // Continued asynchronously: the next row's opener must not run on top of this one's stack, nor a thousand of them.
    private readonly TaskCompletionSource _built = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _saved = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task<TAggregate>? _opened;
    private bool _taken;

    /// <summary>What the opener built and waits to have saved; null when it ended by itself, or was refused.</summary>
    internal TAggregate? Built { get; private set; }

    /// <summary>Runs <paramref name="opener" /> until it waits for the save, or has ended.</summary>
    internal async Task Start(Func<Task<TAggregate>> opener)
    {
        _opened = Run(opener);
        if (await Task.WhenAny(_opened, _built.Task).ConfigureAwait(false) == _opened)
        {
            await _opened.ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Whether the base <c>Create</c> the flow is in is this row's: the first one of its opener, which then builds
    ///     through <see cref="Hold" />. Any other saves what it makes as it always does.
    /// </summary>
    internal bool Takes()
    {
        var first = !_taken;
        _taken = true;
        return first;
    }

    /// <summary>Hands over what <paramref name="build" /> makes, and returns it once the set is saved.</summary>
    internal async Task<TAggregate> Hold(Func<Task<TAggregate>> build)
    {
        var aggregate = await build().ConfigureAwait(false);
        if (Alone)
        {
            await saveAlone(aggregate).ConfigureAwait(false);
            return aggregate;
        }

        Built = aggregate;
        _built.SetResult();
        await _saved.Task.ConfigureAwait(false);
        return aggregate;
    }

    /// <summary>The set is saved: the opener runs to its end, and hands back what it returns.</summary>
    internal Task<TAggregate> Finish()
    {
        _saved.TrySetResult();
        return _opened!;
    }

    /// <summary>The set is not saved: the opener is told <paramref name="why" />, as its own save would tell it, and ends.</summary>
    internal async Task Abandon(Exception why)
    {
        if (_opened is null or { IsCompleted: true })
        {
            return;
        }

        _saved.TrySetException(why);

        // What the opener makes of it changes nothing: the call is refused, and its transaction rolls back.
        await ((Task)_opened).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private async Task<TAggregate> Run(Func<Task<TAggregate>> opener)
    {
        Enter();
        return await opener().ConfigureAwait(false);
    }
}
