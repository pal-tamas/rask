namespace Rask.Server.Forms;

/// <summary>The stamps whose submit has begun on this host, each for as long as it could be posted again.</summary>
/// <remarks>
///     This host's alone: two hosts behind one address, or a restart between two posts, can take one form twice. What must never happen twice needs a rule in the
///     database. It holds so many and no more; when it is full the oldest is forgotten, and the host is told.
/// </remarks>
internal sealed class UsedStamps(TimeProvider clock, TimeSpan lifetime, Action forgets, int most = 100_000)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, Turn> _turns = [];
    private readonly Queue<(Guid Once, DateTimeOffset Until)> _order = new();

    /// <summary>Claims <paramref name="once" />: the first who asks runs the submit, and everyone after him is handed the first one's turn.</summary>
    internal (Turn Turn, bool IsFirst) Begin(Guid once)
    {
        var now = clock.GetUtcNow();
        var isFull = false;
        (Turn, bool) answer;
        lock (_gate)
        {
            while (_order.TryPeek(out var oldest) && oldest.Until <= now)
            {
                _turns.Remove(_order.Dequeue().Once);
            }

            if (_turns.TryGetValue(once, out var begun))
            {
                return (begun, false);
            }

            if (_turns.Count >= most)
            {
                _turns.Remove(_order.Dequeue().Once);
                isFull = true;
            }

            var turn = new Turn();
            _turns.Add(once, turn);
            _order.Enqueue((once, now + lifetime));
            answer = (turn, true);
        }

        if (isFull)
        {
            forgets();
        }

        return answer;
    }

    /// <summary>One submit, from its beginning to its answer.</summary>
    internal sealed class Turn
    {
        private readonly TaskCompletionSource<string?> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Where the first post was sent on to, once it is over; null when it was refused or failed, and the page is the answer.</summary>
        internal Task<string?> Answer => _done.Task;

        /// <summary>The submit is over. Said once; a second word changes nothing.</summary>
        internal void Done(string? sentTo) => _done.TrySetResult(sentTo);
    }
}
