using Rask.Core.Diagnostics;
using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

// StateHasChanged from a thread that is not rendering: a component follows a source outside the page — a
// singleton's event raised by a background poller — and is asked to render from whatever thread raised it, while
// another thread may be rendering it. The request is never lost, the component's own bookkeeping is never torn,
// and a session asked without end says who asked.
[Collection("ConsoleRedirect")]
public sealed partial class FollowedSourceDirtyMarkTests
{
    [Fact]
    public void A_request_from_another_thread_inside_a_render_that_then_throws_is_drawn_by_the_next_render()
    {
        var sp = RenderHarness.EmptyServices();
        var child = new Follower();
        var host = new FollowerHost(child);
        host.RenderAsLiveRoot(sp);
        child.DuringRender(() =>
        {
            child.FollowFromOutside("new");
            throw new InvalidOperationException("the render fails after the source moved");
        });

        host.PropsChanged = true;
        Assert.Throws<InvalidOperationException>(() => host.RenderAsLiveRoot(sp));
        child.DuringRender(null);
        host.PropsChanged = false;
        var html = host.RenderAsLiveRoot(sp);

        Assert.Contains("new", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requests_from_many_threads_while_another_renders_lose_nothing_and_tear_nothing()
    {
        var sp = RenderHarness.EmptyServices();
        var first = new Follower();
        var second = new Follower();
        var host = new FollowerHost(first, second);
        host.RenderAsLiveRoot(sp);
        using var stop = new CancellationTokenSource();
        var value = 0;
        var asking = Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(
            () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var next = Interlocked.Increment(ref value).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    first.FollowOnThisThread(next);
                    second.FollowOnThisThread(next);
                }
            },
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();

        for (var render = 0; render < 2_000; render++)
        {
            host.RenderAsLiveRoot(sp);
        }

        await stop.CancelAsync();
        await Task.WhenAll(asking);
        first.FollowOnThisThread("last");
        second.FollowOnThisThread("last");
        var html = host.RenderAsLiveRoot(sp);

        Assert.Equal(2, html.Split("last").Length - 1);
        Assert.Equal(1, first.FirstRenders);
        Assert.Equal(1, second.FirstRenders);
        Assert.False(first.IsRenderRequestedForTest);
        Assert.False(second.IsRenderRequestedForTest);
    }

    [Fact]
    public void Renders_asked_for_without_end_are_made_at_once_up_to_the_streak_and_then_after_a_pause_one_at_a_time()
    {
        var pace = new RenderPace();

        var atFullSpeed = Enumerable.Range(1, RenderPace.Streak - 1).Select(_ => pace.Next(null, chained: true)).ToArray();
        var atTheStreak = pace.Next(null, chained: true);
        var whileOneWaits = pace.Next(null, chained: true);
        pace.PauseOver();
        var afterItsPause = pace.Next(null, chained: true);

        Assert.All(atFullSpeed, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
        Assert.Equal(RenderPace.Turn.AfterAPause, atTheStreak);
        Assert.Equal(RenderPace.Turn.Taken, whileOneWaits);
        Assert.Equal(RenderPace.Turn.AfterAPause, afterItsPause);
    }

    [Fact]
    public void Renders_left_behind_by_events_are_made_at_once_however_many_and_start_no_row()
    {
        var pace = new RenderPace();

        var afterEvents = Enumerable.Range(1, RenderPace.Streak * 3).Select(_ => pace.Next(null, chained: false)).ToArray();
        var thenARow = Enumerable.Range(1, RenderPace.Streak - 1).Select(_ => pace.Next(null, chained: true)).ToArray();

        Assert.All(afterEvents, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
        Assert.All(thenARow, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
    }

    [Fact]
    public void A_session_slowed_for_being_asked_without_end_says_once_which_components_asked()
    {
        var pace = new RenderPace();
        var reported = Reported(() =>
        {
            for (var render = 1; render <= RenderPace.Streak + 5; render++)
            {
                pace.Asked(new Follower());
                pace.Asked(new FollowerHost());
                pace.Next("s1", chained: true);
            }
        });

        var said = Assert.Single(reported, static e => e.Message.Contains("renders in a row", StringComparison.Ordinal));

        Assert.Equal(RaskLogLevel.Warning, said.Level);
        Assert.Equal("Rask.Live", said.Category);
        Assert.Contains("Session " + RenderPace.Named("s1"), said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("s1 ", said.Message, StringComparison.Ordinal);
        Assert.Contains("Asked by: Follower, FollowerHost.", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_that_each_take_longer_than_the_quiet_are_still_a_row_and_are_slowed()
    {
        // A loaded machine: every render takes two seconds, and the next starts the moment the last one ends.
        var clock = new ManualClock();
        var pace = new RenderPace(clock);

        var turns = Enumerable.Range(1, RenderPace.Streak).Select(_ =>
        {
            pace.Began();
            clock.Advance(TimeSpan.FromSeconds(2));
            return pace.Next(null, chained: true);
        }).ToArray();

        Assert.All(turns[..^1], static turn => Assert.Equal(RenderPace.Turn.Now, turn));
        Assert.Equal(RenderPace.Turn.AfterAPause, turns[^1]);
    }

    [Fact]
    public void A_quiet_between_one_render_and_the_next_ends_the_row()
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);
        for (var render = 1; render < RenderPace.Streak; render++)
        {
            pace.Began();
            pace.Next(null, chained: true);
        }

        clock.Advance(RenderPace.Quiet + TimeSpan.FromMilliseconds(1));
        pace.Began();
        var afterTheQuiet = pace.Next(null, chained: true);

        Assert.Equal(RenderPace.Turn.Now, afterTheQuiet);
    }

    [Fact]
    public void Renders_each_asked_for_by_a_hook_of_the_one_before_are_slowed_though_every_answer_takes_half_a_second()
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);

        var turns = Loop(pace, RenderPace.Streak, () => clock.Advance(RenderPace.Within / RenderPace.Streak));

        Assert.All(turns[..^1], static turn => Assert.Equal(RenderPace.Turn.Now, turn));
        Assert.Equal(RenderPace.Turn.AfterAPause, turns[^1]);
        Assert.Equal(RenderPace.Turn.Taken, pace.Ask(null));
        pace.PauseOver();
        Assert.Equal(RenderPace.Turn.Now, pace.Ask(null));
        Assert.Equal(RenderPace.Turn.AfterAPause, pace.Ask(null));
    }

    [Fact]
    public void A_hook_that_asks_for_render_after_render_from_its_mount_is_no_row()
    {
        var pace = new RenderPace(new ManualClock());
        Walk(pace);
        var mountedIn = pace.Depth;

        for (var tick = 1; tick <= RenderPace.Most * 2; tick++)
        {
            pace.AskedAfter(mountedIn);
            Assert.Equal(RenderPace.Turn.Now, pace.Ask(null));
            Walk(pace);
        }

        Assert.Equal(1, pace.Depth);
    }

    [Fact]
    public void A_countdown_whose_hook_asks_for_its_next_second_is_never_slowed_and_never_stopped()
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);

        var turns = Loop(pace, RenderPace.Most * 2, () => clock.Advance(TimeSpan.FromSeconds(1)));

        Assert.All(turns, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
    }

    [Fact]
    public void A_render_from_outside_made_while_a_row_goes_on_waits_with_it_and_does_not_end_it()
    {
        var pace = new RenderPace(new ManualClock());
        Loop(pace, RenderPace.Streak, static () => { });
        LetThrough(pace);
        Walk(pace);

        pace.AskedFromOutside();
        Walk(pace);
        Assert.Equal(0, pace.Depth);

        pace.AskedFromOutside();
        Assert.Equal(RenderPace.Turn.AfterAPause, pace.Ask(null));
    }

    // Twenty components that each ask after every render, one by one between renders. They share the context their walk gave
    // them: counted there, the eleventh ask passed for a poll's, the row began again at zero, and no pause ever came.
    [Fact]
    public void A_page_of_many_components_that_ask_after_every_render_is_slowed()
    {
        var pace = new RenderPace(new ManualClock());
        var turn = new PageTurn();
        List<RenderPace.Turn> turns = [];
        Walk(pace);

        for (var round = 1; round <= RenderPace.Most && !turns.Contains(RenderPace.Turn.AfterAPause); round++)
        {
            IHookContext hooks = new RenderedHooksContext(turn, pace.Depth);
            for (var component = 1; component <= 20; component++)
            {
                pace.AskedAfter(hooks.Depth, hooks.Polls());
                turns.Add(pace.Ask(null));
                if (turns[^1] == RenderPace.Turn.Now)
                {
                    Walk(pace);
                }
            }
        }

        Assert.Contains(RenderPace.Turn.AfterAPause, turns);
    }

    // Two hooks a render, each answered on its own: the renders double at every step, and the row is short.
    [Fact]
    public void Renders_a_few_deep_are_slowed_once_there_are_too_many_of_them()
    {
        var pace = new RenderPace(new ManualClock());
        Walk(pace);
        Assert.Equal(RenderPace.Turn.Now, Asked(pace, after: 0));

        var turns = Enumerable.Range(1, RenderPace.Shallow + 1).Select(_ => Asked(pace, after: 1)).ToArray();

        Assert.All(turns[..^1], static turn => Assert.Equal(RenderPace.Turn.Now, turn));
        Assert.Equal(RenderPace.Turn.AfterAPause, turns[^1]);

        // Asked for, and made when it may be at once.
        static RenderPace.Turn Asked(RenderPace pace, int after)
        {
            pace.AskedAfter(after);
            var turn = pace.Ask(null);
            if (turn == RenderPace.Turn.Now)
            {
                Walk(pace);
            }

            return turn;
        }
    }

    // Named for its renders asked for during one another, a page whose hooks answer between them as well went on at full speed
    // after its first pause, until those had made a row of their own.
    [Fact]
    public void A_page_slowed_for_what_it_asks_during_its_renders_is_slowed_for_what_its_hooks_ask_between_them()
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);
        Loop(pace, 5, static () => { });
        var named = Chained(pace);

        clock.Advance(RenderPace.Pause);
        LetThrough(pace);
        Walk(pace);
        pace.AskedAfter(pace.Depth);

        Assert.Equal(RenderPace.Turn.AfterAPause, named);
        Assert.InRange(pace.Depth, 2, RenderPace.Streak - 1);
        Assert.Equal(RenderPace.Turn.AfterAPause, pace.Ask(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Such_a_row_is_over_once_the_page_is_drawn_from_outside_or_is_quiet(bool quiet)
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);
        Loop(pace, 5, static () => { });
        var named = Chained(pace);
        LetThrough(pace);
        Walk(pace);

        if (quiet)
        {
            clock.Advance(RenderPace.Quiet + TimeSpan.FromMilliseconds(1));
        }
        else
        {
            pace.AskedFromOutside();
            Assert.Equal(RenderPace.Turn.Now, pace.Ask(null));
            Walk(pace);
        }

        Assert.Equal(RenderPace.Turn.AfterAPause, named);
        Assert.All(Loop(pace, 3, static () => { }), static turn => Assert.Equal(RenderPace.Turn.Now, turn));
    }

    // The first render asked for during another cleared who had asked, and the page was named as asked for by nobody.
    [Fact]
    public void A_page_slowed_for_what_its_hooks_ask_is_named_with_them_though_one_asked_during_a_render()
    {
        var pace = new RenderPace(new ManualClock());
        var turn = RenderPace.Turn.Now;
        var reported = Reported(() =>
        {
            Walk(pace);
            pace.AskedAfter(pace.Depth);
            Walk(pace);
            for (var render = 1; render <= RenderPace.Shallow; render++)
            {
                pace.AskedAfter(1);
                Walk(pace);
                pace.Asked(new Follower());
            }

            Assert.Equal(RenderPace.Turn.Now, pace.Next("s1", chained: true));
            turn = pace.Ask("s1");
        });

        Assert.Equal(RenderPace.Turn.AfterAPause, turn);
        Assert.Contains("Asked by: Follower.", Assert.Single(reported).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_pushed_five_times_a_second_that_reads_in_two_steps_each_time_is_never_slowed()
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);
        List<RenderPace.Turn> turns = [];

        for (var push = 1; push <= RenderPace.Most * 5; push++)
        {
            pace.AskedFromOutside();
            turns.Add(pace.Ask(null));
            Walk(pace);
            for (var step = 1; step <= 2; step++)
            {
                pace.AskedAfter(pace.Depth);
                turns.Add(pace.Ask(null));
                Walk(pace);
            }

            clock.Advance(TimeSpan.FromMilliseconds(200));
        }

        Assert.All(turns, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
    }

    // Saves of what a page reads, twice a second, each answered inside the render that shows it: every one drew the page twice,
    // the second counted as asked for during the first, and the tenth save's was named and waited out a pause.
    [Fact]
    public void Saves_that_each_draw_a_page_twice_are_no_row_however_many_come()
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);
        List<RenderPace.Turn> turns = [];
        List<int> depths = [];

        for (var save = 1; save <= RenderPace.Streak * 3; save++)
        {
            pace.AskedFromOutside();
            turns.Add(pace.Ask(null));
            Walk(pace);
            depths.Add(pace.Depth);
            pace.AskedAfter(pace.Depth);
            turns.Add(pace.Next(null, chained: true));
            turns.Add(pace.Ask(null));
            Walk(pace);
            pace.LeftNothing();
            clock.Advance(RenderPace.Quiet / 2);
        }

        Assert.All(turns, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
        Assert.All(depths, static depth => Assert.Equal(0, depth));
    }

    // Each render has the next one asked for while it is made: a source faster than the page, slowed as ever.
    [Fact]
    public void A_source_that_asks_during_every_render_is_slowed()
    {
        var pace = new RenderPace(new ManualClock());

        var turns = Enumerable.Range(1, RenderPace.Streak).Select(_ =>
        {
            Walk(pace);
            pace.AskedFromOutside();
            return pace.Next(null, chained: true);
        }).ToArray();

        Assert.All(turns[..^1], static turn => Assert.Equal(RenderPace.Turn.Now, turn));
        Assert.Equal(RenderPace.Turn.AfterAPause, turns[^1]);
    }

    // A page that opens reads a dozen things one after another, and each answer may land while the one before is drawn.
    [Fact]
    public void Answers_to_the_hooks_of_one_render_are_one_step_of_its_row_however_many_land_during_a_render()
    {
        var pace = new RenderPace(new ManualClock());
        List<RenderPace.Turn> turns = [];
        Walk(pace);
        var openedIn = pace.Depth;

        for (var answer = 1; answer <= RenderPace.Streak * 3; answer++)
        {
            pace.AskedAfter(openedIn);
            turns.Add(pace.Next(null, chained: true));
            turns.Add(pace.Ask(null));
            Walk(pace);
        }

        Assert.All(turns, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_asks_from_outside_after_a_row_waits_only_while_the_row_may_go_on(bool over)
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);
        var turns = Loop(pace, RenderPace.Streak, static () => { });
        LetThrough(pace);
        Walk(pace);

        // A hook of the row may take this long to ask: ten renders in five seconds are one every half.
        clock.Advance(RenderPace.Within / RenderPace.Streak + (over ? TimeSpan.FromMilliseconds(1) : TimeSpan.Zero));
        pace.AskedFromOutside();

        Assert.Equal(RenderPace.Turn.AfterAPause, turns[^1]);
        Assert.Equal(over ? RenderPace.Turn.Now : RenderPace.Turn.AfterAPause, pace.Ask(null));
    }

    [Theory]
    [InlineData(false, RaskLogLevel.Information, "what Follower read is saved faster than the page can show it")]
    [InlineData(true, RaskLogLevel.Warning, "Asked by: FollowerHost, and saves of what Follower read.")]
    public void A_page_slowed_for_saves_from_elsewhere_blames_no_component_that_only_reads_them(
        bool oneAsksItself, RaskLogLevel level, string said)
    {
        var pace = new RenderPace(new ManualClock());
        var reported = Reported(() =>
        {
            for (var render = 1; render <= RenderPace.Streak; render++)
            {
                Walk(pace);
                pace.AskedFromOutside();
                pace.Asked(new Follower(), saved: true);
                if (oneAsksItself)
                {
                    pace.Asked(new FollowerHost());
                }

                pace.Next("s1", chained: true);
            }
        });

        var report = Assert.Single(reported);
        Assert.Equal(level, report.Level);
        Assert.Contains(said, report.Message, StringComparison.Ordinal);
    }

    // A hook notes what it asks for and then asks: a walk begun in between takes the note with it, and the hook's own
    // render is left without one.
    [Fact]
    public void A_render_whose_hooks_note_another_walk_took_goes_on_with_the_row()
    {
        var pace = new RenderPace(new ManualClock());
        Loop(pace, 4, static () => { });
        Walk(pace);

        Walk(pace);

        Assert.Equal(4, pace.Depth);
    }

    // Several pushes a second for minutes, each handing a child something it reads: two renders a push.
    [Fact]
    public void A_page_a_timer_or_events_draw_and_that_reads_for_each_is_never_slowed_and_never_stopped()
    {
        var clock = new ManualClock();
        var pace = new RenderPace(clock);
        List<RenderPace.Turn> turns = [];

        for (var push = 1; push <= RenderPace.Most * 5; push++)
        {
            pace.AskedFromOutside();
            turns.Add(pace.Ask(null));
            Walk(pace);
            clock.Advance(TimeSpan.FromMilliseconds(20));
            pace.AskedAfter(pace.Depth);
            turns.Add(pace.Ask(null));
            Walk(pace);
            clock.Advance(TimeSpan.FromMilliseconds(180));
        }

        Assert.All(turns, static turn => Assert.Equal(RenderPace.Turn.Now, turn));
    }

    // The worst a busy page does: every render shows a read that came back and a push at once, so none begins at zero.
    [Fact]
    public void A_page_whose_every_render_shows_both_a_read_and_a_push_is_slowed_and_never_stopped()
    {
        var pace = new RenderPace(new ManualClock());
        var reported = Reported(() =>
        {
            Walk(pace);
            for (var push = 1; push <= RenderPace.Most * 5; push++)
            {
                pace.AskedAfter(pace.Depth);
                pace.AskedFromOutside();
                var turn = pace.Ask(null);
                Assert.NotEqual(RenderPace.Turn.Taken, turn);
                if (turn == RenderPace.Turn.AfterAPause)
                {
                    LetThrough(pace);
                }

                Walk(pace);
            }
        });

        Assert.DoesNotContain(reported, static e => e.Message.Contains("is left as it stands", StringComparison.Ordinal));
    }

    // The same page drawn by a poll of its own instead of a push: a hook that has asked since its mount.
    [Fact]
    public void A_page_whose_every_render_shows_both_a_read_and_a_poll_from_its_mount_is_slowed_and_never_stopped()
    {
        var pace = new RenderPace(new ManualClock());
        var turns = new List<RenderPace.Turn>();
        Walk(pace);
        var mountedIn = pace.Depth;

        for (var poll = 1; poll <= RenderPace.Most * 5; poll++)
        {
            pace.AskedAfter(pace.Depth);
            pace.AskedAfter(mountedIn, polls: true);
            turns.Add(pace.Ask(null));
            if (turns[^1] == RenderPace.Turn.AfterAPause)
            {
                LetThrough(pace);
            }

            Walk(pace);
        }

        Assert.DoesNotContain(RenderPace.Turn.Taken, turns);
        Assert.Contains(RenderPace.Turn.AfterAPause, turns);
    }

    [Fact]
    public void A_row_that_goes_on_is_stopped_and_said_once_and_goes_on_once_something_outside_asks()
    {
        var pace = new RenderPace(new ManualClock());
        RenderPace.Turn[] stopped = [];
        var reported = Reported(() =>
        {
            // Counted from the first render past the streak.
            Loop(pace, RenderPace.Most + RenderPace.Streak - 1, static () => { });
            LetThrough(pace);
            Walk(pace);
            pace.AskedAfter(pace.Depth);
            stopped = [pace.Ask("s1"), pace.Ask("s1"), pace.Next("s1", chained: true)];
        });

        Assert.All(stopped, static turn => Assert.Equal(RenderPace.Turn.Taken, turn));
        Assert.Single(reported, static e => e.Message.Contains("is left as it stands", StringComparison.Ordinal));
        pace.AskedFromOutside();
        Assert.Equal(RenderPace.Turn.AfterAPause, pace.Ask(null));
    }

    // The pause is over, and the render it was for is made.
    private static void LetThrough(RenderPace pace)
    {
        pace.PauseOver();
        pace.Ask(null);
    }

    // Renders so many times, each asked for by a hook the one before started, and says what each request was told.
    private static RenderPace.Turn[] Loop(RenderPace pace, int renders, Action beforeAsking)
    {
        Walk(pace);
        var turns = new RenderPace.Turn[renders];
        for (var render = 0; render < renders; render++)
        {
            beforeAsking();
            pace.AskedAfter(pace.Depth);
            turns[render] = pace.Ask(null);
            if (render == renders - 1)
            {
                break;
            }

            if (turns[render] == RenderPace.Turn.AfterAPause)
            {
                LetThrough(pace);
            }

            Walk(pace);
        }

        return turns;
    }

    private static void Walk(RenderPace pace) => pace.WalkStarts();

    // So many renders, each asked for during the one before, that they are slowed; and what the last was told.
    private static RenderPace.Turn Chained(RenderPace pace)
    {
        var turn = RenderPace.Turn.Now;
        for (var render = 1; render <= RenderPace.Streak; render++)
        {
            turn = pace.Next(null, chained: true);
        }

        return turn;
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _now = 1;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Volatile.Read(ref _now);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _now, by.Ticks);
    }

    private static List<RaskDiagnosticEvent> Reported(Action act)
    {
        var captured = new List<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(e =>
        {
            lock (captured)
            {
                captured.Add(e);
            }
        });
        act();

        return captured;
    }

    private sealed class FollowerHost(params Follower[] children) : Component
    {
        /// <summary>Whether the next render hands its children changed props.</summary>
        public bool PropsChanged { get; set; }

        protected override Component? Render()
        {
            var ctx = LiveRenderContext.Current!;
            var drawn = new Component[children.Length];
            for (var i = 0; i < children.Length; i++)
            {
                var child = children[i];
                drawn[i] = ctx.GetOrCreate(_ => child);
                LiveRenderContext.NotifyParameters(drawn[i], PropsChanged);
            }

            return Div[drawn];
        }
    }

    // Draws what a source outside the page last told it.
    private sealed class Follower : Component
    {
        private volatile string _shown = "old";
        private int _firstRenders;

        private Action? _duringRender;

        /// <summary>Runs <paramref name="act" /> inside the next renders, after the state they draw has been read.</summary>
        public void DuringRender(Action? act) => _duringRender = act;

        public int FirstRenders => Volatile.Read(ref _firstRenders);

        public void FollowOnThisThread(string shown)
        {
            _shown = shown;
            StateHasChanged();
        }

        public void FollowFromOutside(string shown)
        {
            var outside = new Thread(() => FollowOnThisThread(shown));
            outside.Start();
            outside.Join();
        }

        protected override Task OnFirstRender()
        {
            Interlocked.Increment(ref _firstRenders);
            return Task.CompletedTask;
        }

        protected override Component? Render()
        {
            var shown = _shown;
            _duringRender?.Invoke();
            return Span[shown];
        }
    }
}
