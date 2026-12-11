namespace Rask.Core.Querying;

/// <summary>
///     One read of a shared result on its way, and the queries waiting for it: it runs under its own cancellation, so a
///     page that leaves stops waiting without stopping it for the others, and it stops when the last one stops waiting.
/// </summary>
/// <param name="began">When it began: every write committed before it is in what it reads.</param>
/// <param name="cancellation">Its own cancellation, let go by <see cref="Ended" />.</param>
internal sealed class SharedRead(DateTimeOffset began, CancellationTokenSource cancellation)
{
    private readonly CancellationTokenSource _cancellation = cancellation;
    private readonly TaskCompletionSource<object?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal DateTimeOffset Began { get; } = began;

    /// <summary>A save it may have missed committed after it began: what it brings is out of date when it lands.</summary>
    internal bool Outdated { get; set; }

    /// <summary>The queries waiting for it.</summary>
    internal int Waiters { get; set; }

    internal bool IsCancelled { get; private set; }

    internal CancellationToken Token => _cancellation.Token;

    internal Task<object?> Answer => _answer.Task;

    internal void Land(object? value) => _answer.TrySetResult(value);

    internal void Fail(Exception error)
    {
        if (error is OperationCanceledException && IsCancelled)
        {
            _answer.TrySetCanceled(Token);
        }
        else
        {
            _answer.TrySetException(error);
        }
    }

    /// <summary>Nobody waits for it any more, or its result was dropped.</summary>
    internal void Cancel()
    {
        IsCancelled = true;
        try
        {
            _cancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It ended between the check and here.
        }
    }

    /// <summary>It ended: its cancellation is let go.</summary>
    internal void Ended() => _cancellation.Dispose();
}
