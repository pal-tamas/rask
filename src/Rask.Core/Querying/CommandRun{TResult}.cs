namespace Rask.Core.Querying;

/// <summary>One run of a command that answers with a <typeparamref name="TResult" />.</summary>
internal sealed class CommandRun<TResult> : CommandRun
{
    private readonly TaskCompletionSource<Task<TResult>> _began = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Says the run is on its way: <paramref name="ending" /> ends as it does.</summary>
    internal void Began(Task<TResult> ending) => _began.SetResult(ending);

    /// <summary>Waits for the run another call began, and ends as it does.</summary>
    internal async Task<TResult> Joined() => await (await _began.Task.ConfigureAwait(false)).ConfigureAwait(false);
}
