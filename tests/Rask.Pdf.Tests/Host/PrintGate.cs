namespace Rask.Pdf.Tests.Host;

/// <summary>
/// What the held pages' data waits on: closed until the test opens it, so a page is held past its time to settle for as
/// long as the test needs — never for a guessed delay.
/// </summary>
public sealed class PrintGate
{
    private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The page's data, once the gate is open.</summary>
    public async Task<string> Rows()
    {
        _reached.TrySetResult();
        await _open.Task.ConfigureAwait(false);
        return "Betöltött sorok";
    }

    /// <summary>Lets every page waiting here through.</summary>
    public void Open() => _open.TrySetResult();

    /// <summary>Opens the gate once a page waits at it, so the page's load is still out when its render is taken, then lands.</summary>
    public void OpenWhenReached()
    {
        // Observed by the page that waits on the gate: this continuation only opens it.
        _ = _reached.Task.ContinueWith(_ => Open(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }
}
