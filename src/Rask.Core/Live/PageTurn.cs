using System.Diagnostics;
using Rask.Core.Diagnostics;

namespace Rask.Core.Live;

/// <summary>
///     Whose turn it is on a page: a render walk's, or one synchronous stretch of the page's own code — a handler or a
///     lifecycle hook between two awaits, a write of the framework's to a form. One at a time, so a repaint made while a
///     handler works never draws what the handler is halfway through changing.
/// </summary>
/// <remarks>
///     <para>
///         A plain lock, never held across an await: a handler that awaits gives its turn up, the page is drawn
///         ("Saving…"), and the handler takes it again as it comes back. Taken again by the thread that holds it, it costs
///         nothing: a hook inside a walk, a write inside a handler.
///     </para>
///     <para>
///         Code that blocks instead — <c>.Result</c>, <c>.Wait()</c> on work that comes back through the page — would keep
///         the turn from the very work it waits for. Whoever has waited <see cref="Patience" /> goes on without it, as
///         every render did before there was a turn, and the log names the component that holds it and what waits: a page
///         is never stuck for good.
///     </para>
/// </remarks>
/// <param name="services">The session's services, whose host's log a report goes to; null for the flow's or the process's.</param>
internal sealed class PageTurn(IServiceProvider? services = null)
{
    /// <summary>How long a turn is waited for before whoever waits goes on without it.</summary>
    internal static readonly TimeSpan DefaultPatience = TimeSpan.FromSeconds(2);

    private readonly Lock _lock = new();

    // Who holds it, for the report of whoever waited in vain. Written holding the lock, read without it.
    private volatile Type? _holder;
    private volatile string? _doing;
    private volatile Thread? _thread;

    // What was said of the holder once somebody waited in vain: from then on nobody waits for it, and nothing is said twice.
    private volatile Overdue? _overdue;

    // Counts the times the turn was taken: patience is with one holder, not with a page whose turn goes round.
    private volatile int _stint;

    /// <summary><see cref="DefaultPatience" />, settable so a test need not sit it out.</summary>
    internal TimeSpan Patience { get; set; } = DefaultPatience;

    /// <summary>Whether the calling thread has the turn.</summary>
    internal bool IsMine => _lock.IsHeldByCurrentThread;

    /// <summary>Takes the turn until the returned scope is disposed, on this thread.</summary>
    /// <param name="turn">The page's; null for a form or a component of no live page, which nothing else draws.</param>
    /// <param name="by">The component whose code runs; null for a render.</param>
    /// <param name="doing">What it does, as the report says it: <c>a handler</c>, <c>a render</c>.</param>
    /// <returns>The turn.</returns>
    internal static Held Take(PageTurn? turn, Type? by, string doing) => turn is null ? default : turn.Take(by, doing);

    private Held Take(Type? by, string doing)
    {
        if (_lock.IsHeldByCurrentThread)
        {
            _lock.Enter();
            return new Held(this, outermost: false, blocked: null);
        }

        if (!_lock.TryEnter())
        {
            if (WaitedInVain(by, doing) is { } said)
            {
                return new Held(null, outermost: false, said.Waiting ? said.Text : null);
            }
        }

        _stint++;
        (_holder, _doing, _thread) = (by, doing, Thread.CurrentThread);
        return new Held(this, outermost: true, blocked: null);
    }

    // Waits for the turn, and has it when this answers null; what is said of its holder when that one kept it too long.
    private Overdue? WaitedInVain(Type? by, string doing)
    {
        while (true)
        {
            var stint = _stint;
            if (_overdue is { } said && said.Stint == stint)
            {
                return said;
            }

            var since = Stopwatch.GetTimestamp();
            if (_lock.TryEnter(Patience))
            {
                return null;
            }

            if (_stint == stint)
            {
                return _overdue = Said(by, doing, Stopwatch.GetElapsedTime(since), stint);
            }
        }
    }

    // Says what holds the turn, and whether its thread is itself waiting: for a handler to throw where it is.
    private Overdue Said(Type? by, string doing, TimeSpan waited, int stint)
    {
        var (holder, held, thread) = (_holder?.Name ?? "The page", _doing ?? "work", _thread);
        var waiting = thread is { } other && (other.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0;
        var who = by is null ? doing : $"{doing} of {by.Name}";
        var said = $"{holder} has held its page for {waited.TotalSeconds:0.#} s in {held} without awaiting"
            + $"{(waiting ? ", and its thread is itself waiting" : string.Empty)}: {who} went on without its turn, and may draw or read "
            + "what is half changed. Code that blocks on a task (.Result, .Wait(), GetAwaiter().GetResult()) keeps the page from the very "
            + "work it waits for — await it; long work without an await belongs in Task.Run or a job.";
        using var host = Ambient.Enter(services ?? Ambient.Services);
        RaskDiagnostics.Report(RaskLogLevel.Error, "Rask.Live", said);
        return new Overdue(said, waiting, stint);
    }

    private void Leave(bool outermost)
    {
        if (outermost)
        {
            (_holder, _doing, _thread, _overdue) = (null, null, null, null);
        }

        _lock.Exit();
    }

    private sealed record Overdue(string Text, bool Waiting, int Stint);

    /// <summary>A turn taken; disposing it on the same thread gives it up.</summary>
    internal readonly ref struct Held
    {
        private readonly PageTurn? _turn;
        private readonly bool _outermost;

        internal Held(PageTurn? turn, bool outermost, string? blocked) => (_turn, _outermost, Blocked) = (turn, outermost, blocked);

        /// <summary>What kept the turn away, when its thread was blocked; null for a turn that was taken.</summary>
        internal string? Blocked { get; }

        /// <summary>Gives the turn up.</summary>
        public void Dispose() => _turn?.Leave(_outermost);
    }
}
