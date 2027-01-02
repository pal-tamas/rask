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

            while (_turns.Count >= most)
            {
                isFull |= _turns.Remove(_order.Dequeue().Once);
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

    /// <summary>The submit that has begun under <paramref name="once" />; null when none has.</summary>
    internal Turn? Find(Guid once)
    {
        lock (_gate)
        {
            return _turns.GetValueOrDefault(once);
        }
    }

    /// <summary>
    ///     Gives <paramref name="once" /> back, for a submit a rule refused before any handler of the app's began: nothing was done that may not be done twice, and sent
    ///     again it says the same again.
    /// </summary>
    internal void GiveBack(Guid once)
    {
        lock (_gate)
        {
            if (_turns.Remove(once, out var turn))
            {
                turn.IsGivenBack = true;
            }
        }
    }

    /// <summary>One submit, from its beginning to its answer.</summary>
    internal sealed class Turn
    {
        private readonly TaskCompletionSource<string?> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Where the first post was sent on to, once it is over; null when it was refused or failed, and the page is the answer.</summary>
        internal Task<string?> Answer => _done.Task;

        /// <summary>The page a refused one was answered with, for as long as it is kept (<see cref="KeptPages" />).</summary>
        internal KeptPage? Page { get; set; }

        /// <summary>Its stamp may be used again.</summary>
        internal bool IsGivenBack { get; set; }

        /// <summary>The submit is over. Said once; a second word changes nothing.</summary>
        internal void Done(string? sentTo) => _done.TrySetResult(sentTo);
    }
}
