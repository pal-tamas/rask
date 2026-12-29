using System.Diagnostics;
using System.Runtime;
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
///         is never stuck for good. A freshly started process whose first pages are still being compiled is no such code: while its
///         holder runs, and half the time or more went into compiling, the wait goes on.
///     </para>
///     <para>
///         THE TURN COMES FIRST. Whoever waits for it holds nothing the page's code may be waiting for, or the two wait for
///         each other until the patience of one ends: a repaint that held <c>Navigator.Moving</c> met the handler that was
///         navigating, and the toast it had just raised was drawn on the page it left (Eszaf, 2026-12-29). The order is
///     </para>
///     <list type="number">
///         <item>the session's <c>Lock</c> and its render lock: only ever awaited, never blocked on, by code that has the turn;</item>
///         <item>the turn;</item>
///         <item><c>Navigator.Moving</c>, then the tree (<c>LiveSessionBase._treeGate</c>);</item>
///         <item>every other lock of the framework's, each held for its own few lines, with no code of the page's inside.</item>
///     </list>
///     <para>
///         The locks of the third line are told to the turn (<see cref="Precedes" />), and Rask's own tests refuse a turn asked
///         for under one (<see cref="OrderChecked" />). A lock of the app's cannot be told: so a render that finds the turn
///         taken does not wait for it on the thread that asked — a service raising its event inside a lock — but on one of
///         its own (<see cref="TryTake" />).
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

    /// <summary>Whether a turn asked for under a lock that comes after it throws, whether or not anybody has the turn. Set by Rask's own tests.</summary>
    internal static bool OrderChecked { get; set; }

    // The page whose turn this thread has waited for in vain and gone on without: what it runs inside waits no second time,
    // for by now it holds the locks that come after the turn.
    [ThreadStatic] private static PageTurn? _goneOnWithout;

    // The page's locks that are taken with the turn or after it, never before.
    private (Lock Lock, string Name)[] _after = [];

    // Completed as the turn is next given up.
    private TaskCompletionSource? _freed;

    /// <summary>Says that <paramref name="theLock" /> is one the turn is never waited for under.</summary>
    internal void Precedes(Lock theLock, string name) => _after = [.. _after, (theLock, name)];

    /// <summary><see cref="DefaultPatience" />, settable so a test need not sit it out.</summary>
    internal TimeSpan Patience { get; set; } = DefaultPatience;

    /// <summary>How long the process has compiled code so far, on all its threads; settable so a test need not start one afresh.</summary>
    internal Func<TimeSpan> Compiled { get; set; } = static () => JitInfo.GetCompilationTime();

    /// <summary>Whether the calling thread has the turn.</summary>
    internal bool IsMine => _lock.IsHeldByCurrentThread;

    /// <summary>Takes the turn until the returned scope is disposed, on this thread.</summary>
    /// <param name="turn">The page's; null for a form or a component of no live page, which nothing else draws.</param>
    /// <param name="by">The component whose code runs; null for a render.</param>
    /// <param name="doing">What it does, as the report says it: <c>a handler</c>, <c>a render</c>.</param>
    /// <returns>The turn.</returns>
    internal static Held Take(PageTurn? turn, Type? by, string doing) => turn is null ? default : turn.Take(by, doing);

    /// <summary>Takes the turn as <see cref="Take(PageTurn?, Type?, string)" /> does when nobody has it, and waits for nobody.</summary>
    /// <param name="turn">The page's.</param>
    /// <param name="doing">What it is wanted for.</param>
    /// <returns>The turn, or one that is <see cref="Held.Missed" />.</returns>
    internal static Held TryTake(PageTurn turn, string doing)
    {
        var again = turn._lock.IsHeldByCurrentThread;
        return turn._lock.TryEnter()
            ? turn.Taken(by: null, doing, first: !again)
            : new Held(turn, How.NotTaken, blocked: null, outer: null);
    }

    /// <summary>Completes once whoever has the turn gives it up; at once when nobody has it.</summary>
    internal Task WhenFree()
    {
        var mine = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var freed = Interlocked.CompareExchange(ref _freed, mine, null) ?? mine;

        // Looked at after it is there to be found: whoever gives the turn up does the two the other way round.
        return _thread is null ? Task.CompletedTask : freed.Task;
    }

    private Held Take(Type? by, string doing)
    {
        if (_lock.IsHeldByCurrentThread)
        {
            _lock.Enter();
            return Taken(by, doing, first: false);
        }

        if (ReferenceEquals(_goneOnWithout, this))
        {
            return new Held(this, How.NotTaken, blocked: null, outer: null);
        }

        if (OrderChecked && HeldOutOfOrder() is { } name)
        {
            throw new InvalidOperationException($"{doing} asked for the page's turn while holding {name}, which comes after it (PageTurn).");
        }

        if (!_lock.TryEnter() && WaitedInVain(by, doing) is { } said)
        {
            return new Held(this, How.Without, said.Waiting ? said.Text : null, GoesOnWithout(this));
        }

        return Taken(by, doing, first: true);
    }

    private Held Taken(Type? by, string doing, bool first)
    {
        if (!first)
        {
            return new Held(this, How.Again, blocked: null, outer: null);
        }

        _stint++;
        (_holder, _doing, _thread) = (by, doing, Thread.CurrentThread);
        return new Held(this, How.First, blocked: null, outer: null);
    }

    // Notes whose turn this thread goes on without, and answers whose it did until now.
    private static PageTurn? GoesOnWithout(PageTurn? turn)
    {
        var before = _goneOnWithout;
        _goneOnWithout = turn;
        return before;
    }

    // The lock this thread holds that comes after the turn, by name; null when it holds none.
    private string? HeldOutOfOrder()
    {
        foreach (var (theLock, name) in _after)
        {
            if (theLock.IsHeldByCurrentThread)
            {
                return name;
            }
        }

        return null;
    }

    // Waits for the turn, and has it when this answers null; what is said of its holder when that one kept it too long.
    private Overdue? WaitedInVain(Type? by, string doing)
    {
        var (since, stint) = (Stopwatch.GetTimestamp(), _stint);
        while (true)
        {
            if (_overdue is { } said && said.Stint == stint)
            {
                return said;
            }

            var compiled = Compiled();
            if (_lock.TryEnter(Patience))
            {
                return null;
            }

            if (_stint != stint)
            {
                (since, stint) = (Stopwatch.GetTimestamp(), _stint);
            }
            else if (Waits(_thread) || Compiled() - compiled < Patience / 2)
            {
                return _overdue = Said(by, doing, Stopwatch.GetElapsedTime(since), stint);
            }
        }
    }

    // A thread whose code is being compiled runs; one that blocks on a task waits.
    private static bool Waits(Thread? thread) =>
        thread?.ThreadState.HasFlag(System.Threading.ThreadState.WaitSleepJoin) == true;

    // Says what holds the turn, and whether its thread is itself waiting: for a handler to throw where it is.
    private Overdue Said(Type? by, string doing, TimeSpan waited, int stint)
    {
        var (holder, held, thread) = (_holder?.Name ?? "The page", _doing ?? "work", _thread);
        var waiting = Waits(thread);
        var who = by is null ? doing : $"{doing} of {by.Name}";
        var said = $"{holder} has held its page for {waited.TotalSeconds:0.#} s in {held} without awaiting"
            + $"{(waiting ? ", and its thread is itself waiting" : string.Empty)}: {who} went on without its turn, and may draw or read "
            + "what is half changed. " + Why(waiting);
        using var host = Ambient.Enter(services ?? Ambient.Services);
        RaskDiagnostics.Report(RaskLogLevel.Error, "Rask.Live", said);
        return new Overdue(said, waiting, stint);
    }

    // Whose fault it is, as far as it can be known: a lock of Rask's this thread holds is Rask's. What the other thread
    // waits on .NET does not tell from outside it; the tool that does is named.
    private string Why(bool waiting)
    {
        if (HeldOutOfOrder() is { } name)
        {
            return $"It waited while holding {name}, which the page's code may be waiting for: a fault of Rask's, not of the app — please report it.";
        }

        const string blocks = "Code that blocks on a task (.Result, .Wait(), GetAwaiter().GetResult()) keeps the page from the very "
            + "work it waits for — await it; long work without an await belongs in Task.Run or a job.";
        return waiting ? $"{blocks} While it hangs, 'dotnet-stack report -p {Environment.ProcessId}' shows what it waits on." : blocks;
    }

    private void Leave(How how, PageTurn? outer)
    {
        switch (how)
        {
            case How.Without:
                GoesOnWithout(outer);
                return;
            case How.NotTaken:
                return;
            case How.First:
                (_holder, _doing, _thread, _overdue) = (null, null, null, null);
                _lock.Exit();
                if (Volatile.Read(ref _freed) is not null)
                {
                    Interlocked.Exchange(ref _freed, null)?.TrySetResult();
                }

                return;
            default:
                _lock.Exit();
                return;
        }
    }

    /// <summary>What a <see cref="Held" /> is.</summary>
    internal enum How
    {
        /// <summary>No page, no turn: a form of a test's.</summary>
        NoPage,

        /// <summary>The turn, taken.</summary>
        First,

        /// <summary>The turn this thread had already.</summary>
        Again,

        /// <summary>Waited for in vain, and gone on without.</summary>
        Without,

        /// <summary>Another's, and not waited for.</summary>
        NotTaken,
    }

    private sealed record Overdue(string Text, bool Waiting, int Stint);

    /// <summary>A turn taken; disposing it on the same thread gives it up.</summary>
    internal readonly ref struct Held
    {
        private readonly PageTurn? _turn;
        private readonly PageTurn? _outer;
        private readonly How _how;

        internal Held(PageTurn turn, How how, string? blocked, PageTurn? outer) => (_turn, _how, Blocked, _outer) = (turn, how, blocked, outer);

        /// <summary>Whether the turn is another's: whoever holds this has none.</summary>
        internal bool Missed => _how is How.Without or How.NotTaken;

        /// <summary>What kept the turn away, when its thread was blocked; null for a turn that was taken.</summary>
        internal string? Blocked { get; }

        /// <summary>Gives the turn up.</summary>
        public void Dispose() => _turn?.Leave(_how, _outer);
    }
}
