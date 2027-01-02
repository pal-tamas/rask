namespace Rask.Server.Forms;

/// <summary>Keeps the pages refused forms were answered with, a few and for a few seconds.</summary>
/// <remarks>
///     A double click sends a form twice, and the browser shows the second answer and never the first. With no runtime on the page nothing tells the reader to wait, so
///     it is common, and without this the message and all that was typed would be in the answer nobody sees.
/// </remarks>
internal sealed class KeptPages(TimeProvider clock)
{
    /// <summary>How long one is kept: as long as two presses of one click, and a slow line, lie apart.</summary>
    internal static readonly TimeSpan For = TimeSpan.FromSeconds(10);

    /// <summary>The most that are kept at once, and the most characters of one.</summary>
    internal const int Most = 16;

    internal const int MostChars = 256 * 1024;

    private readonly Lock _gate = new();
    private readonly Queue<Kept> _kept = new();

    /// <summary>Gives <paramref name="page" /> to whoever asks <paramref name="turn" />, and calls <paramref name="over" /> when it is let go of; at once for one that is too long.</summary>
    internal void Keep(UsedStamps.Turn turn, KeptPage page, Action over)
    {
        if (page.Html.Length > MostChars)
        {
            over();
            return;
        }

        turn.Page = page;
        var kept = new Kept(turn, over);
        Kept? oldest = null;
        lock (_gate)
        {
            _kept.Enqueue(kept);
            if (_kept.Count > Most)
            {
                oldest = _kept.Dequeue();
            }
        }

        oldest?.LetGo();
        kept.Until(clock.CreateTimer(static state => ((Kept)state!).LetGo(), kept, For, Timeout.InfiniteTimeSpan));
    }

    private sealed class Kept(UsedStamps.Turn turn, Action over)
    {
        private ITimer? _timer;
        private int _isOver;

        internal void Until(ITimer timer)
        {
            _timer = timer;
            if (Volatile.Read(ref _isOver) != 0)
            {
                timer.Dispose();
            }
        }

        internal void LetGo()
        {
            if (Interlocked.Exchange(ref _isOver, 1) != 0)
            {
                return;
            }

            turn.Page = null;
            _timer?.Dispose();
            over();
        }
    }
}
