using Rask.Core.Diagnostics;
using Rask.Core.Forms;
using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Live;

// Whose turn it is on a page: a render's or one stretch of its code, never both — and never for good, when the code that
// has it waits for work that needs it. Every other thread here is one the test starts and lets go, so nothing is timed
// but how long a turn is waited for.
[Collection("ConsoleRedirect")]
public sealed class PageTurnTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_turn_is_one_threads_at_a_time_and_its_own_again_and_again()
    {
        var turn = new PageTurn();
        using var taken = new ManualResetEventSlim();
        using var given = new ManualResetEventSlim();
        var other = Task.CompletedTask;
        var tookIt = false;

        using (PageTurn.Take(turn, typeof(Page), "a handler"))
        {
            other = Task.Factory.StartNew(
                () =>
                {
                    taken.Set();
                    using var mine = PageTurn.Take(turn, by: null, "a render");
                    Volatile.Write(ref tookIt, turn.IsMine);
                    given.Set();
                },
                Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            taken.Wait(Token);
            using (PageTurn.Take(turn, typeof(Page), "a form's check"))
            {
                Assert.True(turn.IsMine);
            }

            Assert.True(turn.IsMine);
            Assert.False(given.IsSet);
        }

        await other;
        Assert.True(tookIt);
        Assert.False(turn.IsMine);
    }

    [Fact]
    public async Task Code_that_blocks_on_work_that_needs_its_turn_is_named_and_the_work_goes_on()
    {
        var turn = new PageTurn { Patience = TimeSpan.FromMilliseconds(50) };
        var blocked = string.Empty;
        using var done = new ManualResetEvent(initialState: false);
        var reported = await Reported(() => Task.Factory.StartNew(
            () =>
            {
                using var mine = PageTurn.Take(turn, typeof(Page), "a handler");
                var holder = Thread.CurrentThread;
                var needsTheTurn = Task.Factory.StartNew(
                    () =>
                    {
                        // What is said of the holder is how it stands when the patience ends, so it is asked once it does wait. A bare
                        // handle, for a task's own Wait looks round a few times first and sleeps in between.
                        SpinWait.SpinUntil(() => holder.ThreadState.HasFlag(System.Threading.ThreadState.WaitSleepJoin));
                        try
                        {
                            using var other = PageTurn.Take(turn, typeof(PageTurnTests), "a handler");
                            blocked = other.Blocked ?? string.Empty;
                        }
                        finally
                        {
                            done.Set();
                        }
                    },
                    Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                done.WaitOne();
                needsTheTurn.GetAwaiter().GetResult();
            },
            Token, TaskCreationOptions.LongRunning, TaskScheduler.Default));

        var said = Assert.Single(reported, static e => e.Message.Contains("without awaiting", StringComparison.Ordinal));
        Assert.Equal(RaskLogLevel.Error, said.Level);
        Assert.Contains("Page has held its page", said.Message, StringComparison.Ordinal);
        Assert.Contains("a handler of PageTurnTests went on without its turn", said.Message, StringComparison.Ordinal);
        Assert.Contains(".Result", blocked, StringComparison.Ordinal);
        Assert.False(turn.IsMine);
    }

    // The first pages of a host started a moment ago: the render holds the turn while its code is compiled. Code that blocks
    // meanwhile is still told at once: its thread waits, and compiling is work.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_turn_held_while_the_process_compiles_is_waited_for_unless_its_holder_blocks(bool blocks)
    {
        using var taken = new ManualResetEventSlim();
        using var over = new ManualResetEventSlim();
        var looks = 0;
        var turn = new PageTurn { Patience = TimeSpan.FromMilliseconds(20) };
        turn.Compiled = () =>
        {
            // Two looks a lap: each lap was spent compiling, and after the third the page is drawn.
            if (++looks > 6 && !blocks)
            {
                over.Set();
            }

            return looks * turn.Patience;
        };
        List<RaskDiagnosticEvent> reported = [];
        using var capture = RaskDiagnostics.Capture(reported.Add);

        var drawing = Task.Factory.StartNew(
            () =>
            {
                using var mine = PageTurn.Take(turn, by: null, "a render");
                taken.Set();
                while (!blocks && !over.IsSet)
                {
                    Thread.SpinWait(100);
                }

                over.Wait(TestContext.Current.CancellationToken);
            },
            TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        taken.Wait(TestContext.Current.CancellationToken);
        bool missed;
        using (var hook = PageTurn.Take(turn, by: null, "a lifecycle hook"))
        {
            missed = hook.Missed;
        }

        over.Set();
        await drawing;

        Assert.Equal(blocks, missed);
        Assert.Equal(blocks ? 1 : 0, reported.Count);
    }

    [Fact]
    public async Task A_page_whose_turn_was_waited_for_in_vain_gives_it_to_the_next_as_ever()
    {
        var turn = new PageTurn { Patience = TimeSpan.FromMilliseconds(20) };
        using var let = new ManualResetEventSlim();
        using var held = new ManualResetEventSlim();
        var holder = Task.Factory.StartNew(
            () =>
            {
                using var mine = PageTurn.Take(turn, typeof(Page), "a handler");
                held.Set();
                let.Wait(Token);
            },
            Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        held.Wait(Token);

        await Reported(() =>
        {
            using (PageTurn.Take(turn, by: null, "a render"))
            {
                Assert.False(turn.IsMine);
            }

            return Task.CompletedTask;
        });
        let.Set();
        await holder;

        using (PageTurn.Take(turn, by: null, "a render"))
        {
            Assert.True(turn.IsMine);
        }
    }

    [Fact]
    public async Task A_turn_asked_for_without_waiting_is_missed_while_another_has_it_and_told_of_once_it_is_free()
    {
        var turn = new PageTurn();
        var (missed, ours) = (false, false);
        Task free;

        using (PageTurn.Take(turn, typeof(Page), "a handler"))
        {
            OnAnotherThread(() =>
            {
                using var wanted = PageTurn.TryTake(turn, "a render");
                missed = wanted.Missed;
            });
            free = turn.WhenFree();
            Assert.False(free.IsCompleted);
            using var again = PageTurn.TryTake(turn, "a render");
            ours = !again.Missed;
        }

        await free.WaitAsync(Token);
        using var next = PageTurn.TryTake(turn, "a render");
        Assert.True(missed);
        Assert.True(ours);
        Assert.False(next.Missed);
        Assert.True(turn.IsMine);

        static void OnAnotherThread(Action work)
        {
            var other = new Thread(() => work());
            other.Start();
            other.Join();
        }
    }

    [Fact]
    public void A_turn_asked_for_under_a_lock_that_comes_after_it_is_refused_by_name_with_nobody_in_the_way()
    {
        var turn = new PageTurn();
        var route = new Lock();
        turn.Precedes(route, "the route");

        using (PageTurn.Take(turn, typeof(Page), "a handler"))
        {
            lock (route)
            {
                using var again = PageTurn.Take(turn, by: null, "a render");
                Assert.False(again.Missed);
            }
        }

        InvalidOperationException refused;
        lock (route)
        {
            refused = Assert.Throws<InvalidOperationException>(() => PageTurn.Take(turn, by: null, "a render").Dispose());
        }

        Assert.Contains("a render asked for the page's turn while holding the route", refused.Message, StringComparison.Ordinal);
        Assert.False(turn.IsMine);
    }

    // What it runs inside holds the page's other locks by now: it waits for nobody, and says nothing twice.
    [Fact]
    public async Task Work_that_went_on_without_the_turn_asks_for_it_again_without_waiting()
    {
        var turn = new PageTurn { Patience = TimeSpan.FromMilliseconds(20) };
        using var let = new ManualResetEventSlim();
        using var held = new ManualResetEventSlim();
        var holder = Task.Factory.StartNew(
            () =>
            {
                using var mine = PageTurn.Take(turn, typeof(Page), "a handler");
                held.Set();
                let.Wait(Token);
            },
            Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        held.Wait(Token);
        var missed = (Outer: false, Inner: false);

        var reported = await Reported(() =>
        {
            using var outer = PageTurn.Take(turn, by: null, "a render");
            turn.Patience = Timeout.InfiniteTimeSpan;
            using var inner = PageTurn.Take(turn, typeof(Page), "a lifecycle hook");
            missed = (outer.Missed, inner.Missed);
            return Task.CompletedTask;
        });
        let.Set();
        await holder;

        Assert.Equal((true, true), missed);
        Assert.Single(reported, static e => e.Message.Contains("without its turn", StringComparison.Ordinal));
        using var next = PageTurn.Take(turn, by: null, "a render");
        Assert.False(next.Missed);
    }

    [Fact]
    public async Task A_form_is_not_written_while_the_page_is_drawn()
    {
        var turn = new PageTurn();
        var model = new Page();
        var form = new EditContext(model) { Turn = turn };
        var name = new FieldIdentifier(model, nameof(Page.Name));
        using var began = new ManualResetEventSlim();
        Task check;

        using (PageTurn.Take(turn, by: null, "a render"))
        {
            check = Task.Factory.StartNew(
                () =>
                {
                    began.Set();
                    form.AddValidationMessage(name, "A name is needed.");
                },
                Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            began.Wait(Token);

            Assert.False(form.HasValidationMessages());
        }

        await check;
        Assert.Equal(["A name is needed."], form.GetValidationMessages(name));
    }

    // The list of the picks that wait is read by every control a render draws, and emptied as they are written ahead of the
    // next action: a render draws a control's pick and the model beside it as they were, or as they are after it.
    [Fact]
    public async Task Picks_that_wait_are_not_written_while_the_page_is_drawn()
    {
        var model = new Page { Name = "before" };
        var name = new FieldIdentifier(model, nameof(Page.Name));
        var page = new Handle();
        var picker = new Picker { RenderHandle = page };
        page.Binds = new PendingBinds(picker);
        await PendingBinds.Commit(picker, name, context: null, "picked", () => { model.Name = "picked"; return true; }, static () => Task.CompletedTask);
        using var began = new ManualResetEventSlim();
        Task written;

        using (PageTurn.Take(page.Turn, by: null, "a render"))
        {
            written = Task.Factory.StartNew(
                () =>
                {
                    began.Set();
                    return page.Binds.FlushAsync(static () => { }).AsTask();
                },
                Token, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
            began.Wait(Token);

            Assert.True(PendingBinds.TryPeek(picker, name, out var held));
            Assert.Equal(("picked", "before"), (held, model.Name));
        }

        await written;
        Assert.False(PendingBinds.TryPeek(picker, name, out _));
        Assert.Equal("picked", model.Name);
    }

    // Ui.Error counts a field's messages and then takes the first: cleared in between by a check on another thread, it had
    // none to take, and the reader's whole page became "Something went wrong".
    [Fact]
    public void Messages_a_render_was_handed_stay_as_they_were_when_a_check_clears_them()
    {
        var model = new Page();
        var form = new EditContext(model);
        var name = new FieldIdentifier(model, nameof(Page.Name));
        form.AddValidationMessage(name, "A name is needed.");
        form.AddValidationMessage(name, "Two words at least.");

        var handed = form.GetValidationMessages(name);
        var all = form.GetValidationMessages();
        form.ClearMessages(name);
        form.AddValidationMessage(name, "That name is taken.");

        Assert.Equal(["A name is needed.", "Two words at least."], handed);
        Assert.Equal(["A name is needed.", "Two words at least."], all);
        Assert.Equal(["That name is taken."], form.GetValidationMessages(name));
    }

    private static async Task<List<RaskDiagnosticEvent>> Reported(Func<Task> act)
    {
        List<RaskDiagnosticEvent> captured = [];
        using var capture = RaskDiagnostics.Capture(e =>
        {
            lock (captured)
            {
                captured.Add(e);
            }
        });
        await act();
        return captured;
    }

    private sealed class Page
    {
        public string? Name { get; set; }
    }

    private sealed class Handle : IRenderHandle
    {
        public PageTurn Turn { get; } = new();

        public PendingBinds? Binds { get; set; }

        PageTurn? IRenderHandle.Turn => Turn;

        PendingBinds? IRenderHandle.PendingBinds => Binds;

        public Task RequestRender() => Task.CompletedTask;
    }

    private sealed class Picker : Component, IDeferredBind
    {
        public bool? Live => null;

        protected override Component? Render() => null;
    }
}
