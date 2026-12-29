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
///         end to end never reached its streak — a runaway that was never slowed or named. It ends too when a render leaves
///         nothing to draw (<see cref="LeftNothing" />) and something outside the page asks for the next: a save every
///         half second, each drawn twice, was a row that never ended.
///     </para>
///     <para>
///         A page also loops through its hooks: a render hands a child a new question, the child's hook reads the
///         answer, and the render that shows it hands out another question. Each such render is asked for after the
///         one before has ended, so no scope leaves it behind and no row of the kind above ever holds it back (TA,
///         2026-12-17: 55 renders a second, each reading the database, until no connection was left). Those are
///         counted by what caused them: a render a hook of another render asked for is one deeper than that render
///         (<see cref="Depth" />), however long the hook took. From <see cref="Streak" /> deep, when so many came
///         <see cref="Within" /> a few seconds, every render asked for between events waits its <see cref="Pause" />, and <see cref="Most" /> renders on with nothing from outside asking for one, the page is
///         left as it stands. A page a timer or a published event draws several times a second is no such row, however
///         long it goes on: each of those renders begins at zero, and any of them ends the count to the stop.
///     </para>
/// </remarks>
/// <param name="clock">The session's clock.</param>
/// <param name="services">
///     The session's services, whose host's log a report goes to; null for the process's. A hook that comes back asks from
///     a flow with none of its own (LifecycleSyncContext), and what it reported there reached no host's log.
/// </param>
internal sealed class RenderPace(TimeProvider clock, IServiceProvider? services = null)
{
    /// <summary>How many renders in a row may each be asked for during the one before, at full speed.</summary>
    internal const int Streak = 10;

    /// <summary>How long each further one waits.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    /// <summary>How long without one ends the row.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    /// <summary>The time a <see cref="Streak" /> of renders asked for by each other's hooks takes at most to be a runaway.</summary>
    /// <remarks>Two a second: a countdown that asks for its next second from a hook is none, however long it counts.</remarks>
    internal static readonly TimeSpan Within = TimeSpan.FromSeconds(5);

    /// <summary>How many renders in a row, with no event from outside, before the page is left as it stands.</summary>
    internal const int Most = 240;

    /// <summary>
    ///     How many renders, each two or more deep, <see cref="Within" /> a few seconds make a runaway however shallow its row
    ///     is: hooks whose answers come one by one may each be drawn alone, and a page of many doubles its renders at every
    ///     step long before it is <see cref="Streak" /> deep.
    /// </summary>
    internal const int Shallow = 3 * Streak;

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
    private readonly HashSet<(Type By, bool Saved)> _askers = [];
    private long _lastAt;
    private long _began;
    private int _inARow;
    private bool _pausing;

    // A row whose renders were each asked for during the one before is being slowed, and none begun from outside came since.
    private bool _slowed;
    private volatile bool _listening;

    // The renders each asked for by a hook of the one before: how deep the last walk was, how deep the next one is to
    // be, and how many the row has made past the streak since something outside the page last asked.
    private int _depth;
    private int _asked;
    private int _made;
    private bool _outside;

    // Whether the last scope ended with nothing left to draw, and when a hook or a walk of the page last asked for a render.
    private bool _leftNothing;
    private long _askedAt;

    // When the last renders a hook asked for were made, oldest next, and when one past the streak last was.
    private readonly long[] _hooked = new long[Streak - 1];
    private int _oldest;
    private long _deepAt;

    // And those two or more deep, oldest next.
    private readonly long[] _steps = new long[Shallow];
    private int _oldestStep;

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
            // Neither a hook nor anything outside: the render of a hook whose note an earlier walk took with it — it is
            // noted, then asked for —, or a wave of reads. It is no beginning.
            var depth = _asked > 0 || _outside ? _asked : _depth;
            _slowed &= depth > 0;
            if (_leftNothing && depth == 0)
            {
                // No render of the row before asked for this one: something outside did, with the page as it stood.
                _inARow = 0;
            }

            _leftNothing = false;
            if (RunsAway())
            {
                _made++;
            }
            else
            {
                _made = 0;
                (_said, _stopped) = (_said && _slowed, false);
            }

            Volatile.Write(ref _depth, depth);
            (_asked, _outside) = (0, false);
            if (_depth > 0)
            {
                var now = clock.GetTimestamp();
                _hooked[_oldest] = now;
                _oldest = (_oldest + 1) % _hooked.Length;
                _deepAt = _depth >= Streak ? now : _deepAt;
                if (_depth > 1)
                {
                    _steps[_oldestStep] = now;
                    _oldestStep = (_oldestStep + 1) % _steps.Length;
                }
            }

            _listening = _depth > 1 || _inARow >= ListenFrom;
        }
    }

    /// <summary>A render is being asked for by a hook that a walk <paramref name="depth" /> deep started, or by such a walk itself.</summary>
    /// <param name="depth">How deep that walk was.</param>
    /// <param name="polls">Whether the hook asks again and again (<see cref="IHookContext.Polls" />).</param>
    internal void AskedAfter(int depth, bool polls = false)
    {
        lock (_gate)
        {
            // A hook that goes on asking is no part of a row: it polls, or listens, as a timer does. A loop's asks a few
            // times, at its awaits, and ends.
            if (polls)
            {
                FromOutside();
                return;
            }

            _askedAt = clock.GetTimestamp();
            _asked = Math.Max(_asked, Math.Min(depth + 1, ushort.MaxValue));
        }
    }

    /// <summary>
    ///     Something outside the page — its reader, a published event, a timer, a source it follows — asks for a render:
    ///     the page is drawn for somebody, so the count to the stop begins again.
    /// </summary>
    internal void AskedFromOutside()
    {
        lock (_gate)
        {
            FromOutside();
        }
    }

    /// <summary>A scope has ended with everything asked for in it drawn: whatever asks next was not asked for during it.</summary>
    internal void LeftNothing()
    {
        lock (_gate)
        {
            _leftNothing = true;
        }
    }

    private void FromOutside()
    {
        _made = 0;
        _stopped = false;
        _outside = true;
    }

    /// <summary>Says when a render asked for outside any scope is made: now, or folded into one that waits out a pause.</summary>
    /// <param name="sessionId">The session, as its report names it.</param>
    internal Turn Ask(string? sessionId)
    {
        Report? report;
        Turn turn;
        lock (_gate)
        {
            turn = Asking(sessionId, out report);
        }

        Say(report);
        return turn;
    }

    private Turn Asking(string? sessionId, out Report? report)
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

        // While a row goes on whatever asks waits with it: another row begun beside it would run at full speed.
        var next = Math.Max(_asked, _depth);
        if (IsFromOutsideAlone() && !GoesOn())
        {
            return Turn.Now;
        }

        if (!RunsAway() && !(next > 1 && SlowedLately() && !IsFromOutsideAlone()))
        {
            return Turn.Now;
        }

        if (Stops(sessionId, out report))
        {
            return Turn.Taken;
        }

        _pausing = true;
        if (!_said)
        {
            _said = true;
            report = Slowed(sessionId, next);
        }

        return Turn.AfterAPause;
    }

    // Whether the row has gone on so long that the page is left as it stands. Once it is, it stays so until something
    // outside asks (AskedFromOutside), and is said once.
    private bool Stops(string? sessionId, out Report? report)
    {
        report = null;
        if (!_stopped && _made < Most)
        {
            return false;
        }

        // What was asked for goes with the row: the next request from outside starts afresh.
        _asked = 0;
        if (!_stopped)
        {
            _stopped = true;
            report = new Report(RaskLogLevel.Warning, $"{Who(sessionId)} has made {_made} renders in a row that nothing outside the page asked for, "
                + $"and is left as it stands: it is drawn again when its reader does something or anything outside asks. "
                + $"Asked by: {Askers()}.");
        }

        return true;
    }

    // Whether a row past the streak is going on, and fast: a render that deep is asked for or was just made, and the last
    // of its length came within a few seconds.
    private bool RunsAway() =>
        ((_asked >= Streak || Lately(_deepAt)) && Lately(_hooked[_oldest])) || Lately(_steps[_oldestStep]);

    // Whether the hooks that ask now are those of a row Next slows. They answer between its renders as well as during them, and
    // asked for renders at full speed there until they had made a row of their own.
    private bool SlowedLately() => _slowed && clock.GetElapsedTime(_lastAt) <= Quiet;

    // An event, the reader or a source asks, and no hook's note waits to be drawn: the page is drawn for somebody, and the row is over.
    private bool IsFromOutsideAlone() => _outside && _asked == 0;

    // Whether the render left behind is asked for by hooks the last one did not start, and by nothing else: a page that opens
    // reads a dozen things one by one, and each answer that lands while the one before is drawn is the same step of the row.
    private bool IsAnotherAnswer() => !_outside && _asked > 0 && _asked <= _depth;

    // Whether the page has asked for a render of its own as lately as the hooks of a runaway do: its row has not ended.
    private bool GoesOn() => _askedAt != 0 && clock.GetElapsedTime(_askedAt) <= Within / Streak;

    private bool Lately(long at) => at != 0 && clock.GetElapsedTime(at) <= Within;

    private void Say(Report? report)
    {
        if (report is not null)
        {
            using var host = Ambient.Enter(services ?? Ambient.Services);
            RaskDiagnostics.Report(report.Level, "Rask.Live", report.Text);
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
        Report? report;
        Turn turn;
        lock (_gate)
        {
            turn = Turned(sessionId, chained, out report);
        }

        Say(report);
        return turn;
    }

    private Turn Turned(string? sessionId, bool chained, out Report? report)
    {
        // Quiet runs from the last one's end to the start of the scope that ended now — or to now, when no scope
        // has said it began since.
        var now = clock.GetTimestamp();
        var began = Volatile.Read(ref _began);
        if (_lastAt == 0 || clock.GetElapsedTime(_lastAt, began >= _lastAt ? began : now) > Quiet)
        {
            _inARow = 0;

            // Those of the row before this one; not those of a row of hooks, which is noted from its second step on.
            if (_depth <= 1)
            {
                _askers.Clear();
            }
        }

        _leftNothing = false;
        if (chained)
        {
            _lastAt = now;
            _inARow += IsAnotherAnswer() ? 0 : 1;
            _listening = _inARow >= ListenFrom || _depth > 1;
        }

        report = null;
        if (RunsAway() && Stops(sessionId, out report))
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
            report = Slowed(sessionId, _inARow);
            _askers.Clear();
        }

        var turn = _pausing ? Turn.Taken : Turn.AfterAPause;
        (_pausing, _slowed) = (true, true);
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
    /// <param name="by">The component.</param>
    /// <param name="saved">Whether a save from outside the page changed what it reads.</param>
    internal void Asked(Component by, bool saved = false)
    {
        if (!_listening)
        {
            return;
        }

        lock (_gate)
        {
            _askers.Add((by.GetType(), saved));
        }
    }

    /// <summary>What a row of renders is reported as.</summary>
    private sealed record Report(RaskLogLevel Level, string Text);

    // Saves that come faster than the page is drawn are nobody's fault: slowed all the same, and no warning.
    private Report Slowed(string? sessionId, int renders) => _askers.Count > 0 && _askers.All(static asker => asker.Saved)
        ? new Report(
            RaskLogLevel.Information,
            $"{Who(sessionId)} has made {renders} renders in a row, each for a save made while the one before was being drawn: "
            + $"what {Names(_askers)} read is saved faster than the page can show it. From here one render every "
            + $"{Pause.TotalMilliseconds:0} ms shows the saves made until then, and the reader's events are still answered.")
        : new Report(
            RaskLogLevel.Warning,
            $"{Who(sessionId)} has made {renders} renders in a row "
            + $"that were each asked for while the one before was being made. Asked by: {Askers()}. From here each one waits "
            + $"{Pause.TotalMilliseconds:0} ms, so the page stays current and the reader's events are still answered. A "
            + "component that calls StateHasChanged from every Render does this; so does one whose OnUpdated reads again because "
            + "every render hands it something new, and a source that raises its event faster than the page renders.");

    private static string Who(string? sessionId) =>
        $"[Rask.LiveSession] {(sessionId is null ? "The session" : "Session " + Named(sessionId))}";

    private string Askers()
    {
        var own = _askers.Where(static asker => !asker.Saved).ToArray();
        var saved = _askers.Where(static asker => asker.Saved).ToArray();
        return (own, saved) switch
        {
            ([], []) => "no component's StateHasChanged",
            (_, []) => Names(own),
            ([], _) => $"saves of what {Names(saved)} read",
            _ => $"{Names(own)}, and saves of what {Names(saved)} read",
        };
    }

    private static string Names(IEnumerable<(Type By, bool Saved)> askers) =>
        string.Join(", ", askers.Select(static asker => asker.By.Name).Order(StringComparer.Ordinal));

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
