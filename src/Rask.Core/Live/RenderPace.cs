using System.Security.Cryptography;
using System.Text;
using Rask.Core.Diagnostics;

namespace Rask.Core.Live;

/// <summary>
///     Spaces the renders a session makes after a scope for requests that scope left undrawn, once they come
///     without end, and says which components kept asking.
/// </summary>
/// <remarks>
///     <para>
///         A request that is not drawn inside the dispatch it landed in is never dropped: it is a render of its
///         own, straight after. Such a render may be asked for another while it is being made — a burst from
///         another thread does that, a few times — and a component that asks for a render from every
///         <c>Render</c> does, for ever. The two are told apart by length alone: past <see cref="Streak" />
///         renders in a row that were each asked for during the one before, each further one waits
///         <see cref="Pause" /> first. The page stays current, the session's lock is free between them for the
///         reader's events, and the server does not spin.
///     </para>
///     <para>
///         A row ends when <see cref="Quiet" /> passes between one render's end and the next one's start. The time a
///         render itself takes is not quiet: on a loaded machine one can take longer than that, and a row measured
///         end to end never reached its streak — a runaway that was never slowed or named.
///     </para>
///     <para>
///         A page also loops through its hooks: a render hands a child a new question, the child's hook reads the
///         answer, and the render that shows it hands out another question. Each such render is asked for after the
///         one before has ended, so no scope leaves it behind and no row of the kind above ever holds it back (TA,
///         2026-12-17: 55 renders a second, each reading the database, until no connection was left). Those are
///         counted by what caused them: a render a hook of another render asked for is one deeper than that render
///         (<see cref="Depth" />). From <see cref="Streak" /> deep every render nobody outside asked for waits its
///         <see cref="Pause" />, and <see cref="Most" /> deep the page is not redrawn again until its reader or a
///         published event reaches it.
///     </para>
/// </remarks>
/// <param name="clock">The session's clock.</param>
internal sealed class RenderPace(TimeProvider clock)
{
    /// <summary>How many renders in a row may each be asked for during the one before, at full speed.</summary>
    internal const int Streak = 10;

    /// <summary>How long each further one waits.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    /// <summary>How long without one ends the row.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    /// <summary>How long after a render ended a hook it started may come back and still be part of its row.</summary>
    /// <remarks>Shorter than a second: a countdown that asks for its next second from a hook is no runaway.</remarks>
    internal static readonly TimeSpan Settles = TimeSpan.FromMilliseconds(500);

    /// <summary>How many renders in a row, with no event from outside, before the page is left as it stands.</summary>
    internal const int Most = 240;

    // Said again this often while the row goes on: about once a minute at one render per Pause.
    private const int SaidAgainEvery = 240;

    // Who asked is only collected from here on, so a session that never comes near the limit pays one read.
    private const int ListenFrom = Streak - 3;

    /// <summary>What the request a scope left behind is to become.</summary>
    internal enum Turn
    {
        /// <summary>A render, at once.</summary>
        Now,

        /// <summary>A render, after <see cref="Pause" />.</summary>
        AfterAPause,

        /// <summary>Nothing: a render is already waiting out its pause, and draws this too.</summary>
        Taken,
    }

    private readonly Lock _gate = new();
    private readonly HashSet<Type> _askers = [];
    private long _lastAt;
    private long _began;
    private int _inARow;
    private bool _pausing;
    private volatile bool _listening;

    // The renders each asked for by a hook of the one before: how deep the last walk was, how deep the next one is to
    // be, and how deep the row was when an event from outside last came.
    private int _depth;
    private int _asked;
    private int _from;
    private long _walkedAt;
    private bool _walking;

    // The render a pause ended for is let through; the row has been named, or named as stopped.
    private bool _admitted;
    private bool _said;
    private bool _stopped;

    /// <summary>A pace on the system clock.</summary>
    internal RenderPace()
        : this(TimeProvider.System)
    {
    }

    /// <summary>A scope begins: a render, a dispatch or an event, whose end may leave a request behind.</summary>
    internal void Began() => Volatile.Write(ref _began, clock.GetTimestamp());

    /// <summary>How many renders in a row, each asked for by a hook of the one before, the last walk was.</summary>
    internal int Depth => Volatile.Read(ref _depth);

    /// <summary>A walk of the page begins.</summary>
    internal void WalkStarts()
    {
        lock (_gate)
        {
            if (_asked == 0 && Settled())
            {
                (_depth, _from) = (0, 0);
                (_said, _stopped) = (false, false);
            }
            else
            {
                // A render from outside, made while a row goes on, is no end to it: it is as deep as the last.
                Volatile.Write(ref _depth, Math.Max(_asked, _depth));
            }

            _asked = 0;
            _walking = true;
            _listening = _depth >= ListenFrom || _inARow >= ListenFrom;
        }
    }

    /// <summary>The walk <see cref="WalkStarts" /> began has ended.</summary>
    internal void WalkEnded()
    {
        lock (_gate)
        {
            _walking = false;
            _walkedAt = clock.GetTimestamp();
        }
    }

    /// <summary>A render is being asked for by a hook that a walk <paramref name="depth" /> deep started, or by such a walk itself.</summary>
    /// <param name="depth">How deep that walk was.</param>
    internal void AskedAfter(int depth)
    {
        lock (_gate)
        {
            if (!Settled())
            {
                _asked = Math.Max(_asked, Math.Min(depth + 1, ushort.MaxValue));
            }
        }
    }

    /// <summary>An event from outside the page — its reader's, or a published one — is about to be handled.</summary>
    internal void EventCame()
    {
        lock (_gate)
        {
            _from = _depth;
            _stopped = false;
        }
    }

    /// <summary>Says when a render asked for outside any scope is made: now, or folded into one that waits out a pause.</summary>
    /// <param name="sessionId">The session, as its report names it.</param>
    internal Turn Ask(string? sessionId)
    {
        string? report;
        Turn turn;
        lock (_gate)
        {
            turn = Asking(sessionId, out report);
        }

        Say(report);
        return turn;
    }

    private Turn Asking(string? sessionId, out string? report)
    {
        report = null;
        if (_admitted)
        {
            _admitted = false;
            return Turn.Now;
        }

        if (_pausing)
        {
            return Turn.Taken;
        }

        var next = Math.Max(_asked, _depth);
        if (next < Streak || (_asked == 0 && Settled()))
        {
            return Turn.Now;
        }

        if (Stops(next, sessionId, out report))
        {
            return Turn.Taken;
        }

        _pausing = true;
        if (!_said)
        {
            _said = true;
            report = Report(sessionId, next);
        }

        return Turn.AfterAPause;
    }

    // Whether the row has gone on so long that the page is left as it stands. Said once, until an event comes.
    private bool Stops(int renders, string? sessionId, out string? report)
    {
        report = null;
        if (renders - _from < Most)
        {
            return false;
        }

        // What was asked for goes with the row: a request that comes once the page has settled starts afresh.
        _asked = 0;
        if (!_stopped)
        {
            _stopped = true;
            report = $"{Who(sessionId)} has made {renders - _from} renders in a row that nothing outside the page asked for, "
                + $"and is left as it stands: it is drawn again when its reader does something or a published event reaches it. "
                + $"Asked by: {Askers()}.";
        }

        return true;
    }

    // Whether the last walk ended so long ago that what comes now is no part of its row.
    private bool Settled() => !_walking && (_walkedAt == 0 || clock.GetElapsedTime(_walkedAt) > Settles);

    private static void Say(string? report)
    {
        if (report is not null)
        {
            RaskDiagnostics.Report(RaskLogLevel.Warning, "Rask.Live", report);
        }
    }

    /// <summary>Says when the render for a request a scope left behind is made.</summary>
    /// <param name="sessionId">The session, as its report names it. Null where a process has only one.</param>
    /// <param name="chained">
    ///     Whether that scope was itself such a render, so this one continues a row. One left behind by an
    ///     event's dispatch starts none: a source that ticks while the reader works is not a runaway.
    /// </param>
    internal Turn Next(string? sessionId, bool chained)
    {
        string? report;
        Turn turn;
        lock (_gate)
        {
            turn = Turned(sessionId, chained, out report);
        }

        Say(report);
        return turn;
    }

    private Turn Turned(string? sessionId, bool chained, out string? report)
    {
        // Quiet runs from the last one's end to the start of the scope that ended now — or to now, when no scope
        // has said it began since.
        var now = clock.GetTimestamp();
        var began = Volatile.Read(ref _began);
        if (_lastAt == 0 || clock.GetElapsedTime(_lastAt, began >= _lastAt ? began : now) > Quiet)
        {
            _inARow = 0;
            if (_depth < Streak)
            {
                _askers.Clear();
            }
        }

        if (chained)
        {
            _lastAt = now;
            _inARow++;
            _listening = _inARow >= ListenFrom || _depth >= ListenFrom;
        }

        if (Stops(Math.Max(_asked, _depth), sessionId, out report))
        {
            return Turn.Taken;
        }

        if (_inARow < Streak)
        {
            return Turn.Now;
        }

        if (chained && ((_inARow == Streak && !_said) || _inARow % SaidAgainEvery == 0))
        {
            _said = true;
            report = Report(sessionId, _inARow);
            _askers.Clear();
        }

        var turn = _pausing ? Turn.Taken : Turn.AfterAPause;
        _pausing = true;
        return turn;
    }

    /// <summary>The paused render is about to be made: the next request waits out a pause of its own.</summary>
    internal void PauseOver()
    {
        lock (_gate)
        {
            _pausing = false;
            _admitted = true;

            // The pause is part of the row, not the quiet that ends it.
            _lastAt = clock.GetTimestamp();
        }
    }

    /// <summary>Notes who asked for a render, while a row is long enough to be worth naming.</summary>
    internal void Asked(Component by)
    {
        if (!_listening)
        {
            return;
        }

        lock (_gate)
        {
            _askers.Add(by.GetType());
        }
    }

    private string Report(string? sessionId, int renders) =>
        $"{Who(sessionId)} has made {renders} renders in a row "
        + $"that were each asked for while the one before was being made. Asked by: {Askers()}. From here each one waits "
        + $"{Pause.TotalMilliseconds:0} ms, so the page stays current and the reader's events are still answered. A "
        + "component that calls StateHasChanged from every Render does this; so does one whose OnUpdated reads again because "
        + "every render hands it something new, and a source that raises its event faster than the page renders.";

    private static string Who(string? sessionId) =>
        $"[Rask.LiveSession] {(sessionId is null ? "The session" : "Session " + Named(sessionId))}";

    private string Askers() => _askers.Count == 0
        ? "no component's StateHasChanged"
        : string.Join(", ", _askers.Select(static type => type.Name).Order(StringComparer.Ordinal));

    /// <summary>
    ///     The session as a log line may name it: the first eight hex digits of its id's SHA-256. The id itself is
    ///     what a browser reconnects with, so written into a log it would be a bearer for anyone who reads the log;
    ///     the digest still tells one session's lines from another's and cannot be turned back into the id.
    /// </summary>
    internal static string Named(string sessionId)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(sessionId), digest);
        return Convert.ToHexStringLower(digest[..4]);
    }
}
