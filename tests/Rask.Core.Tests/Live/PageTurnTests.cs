using Rask.Core.Diagnostics;
using Rask.Core.Forms;
using Rask.Core.Live;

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
        var reported = await Reported(() => Task.Factory.StartNew(
            () =>
            {
                using var mine = PageTurn.Take(turn, typeof(Page), "a handler");
                Task.Factory.StartNew(
                    () =>
                    {
                        using var other = PageTurn.Take(turn, typeof(PageTurnTests), "a handler");
                        blocked = other.Blocked ?? string.Empty;
                    },
                    Token, TaskCreationOptions.LongRunning, TaskScheduler.Default).Wait(Token);
            },
            Token, TaskCreationOptions.LongRunning, TaskScheduler.Default));

        var said = Assert.Single(reported, static e => e.Message.Contains("without awaiting", StringComparison.Ordinal));
        Assert.Equal(RaskLogLevel.Error, said.Level);
        Assert.Contains("Page has held its page", said.Message, StringComparison.Ordinal);
        Assert.Contains("a handler of PageTurnTests went on without its turn", said.Message, StringComparison.Ordinal);
        Assert.Contains(".Result", blocked, StringComparison.Ordinal);
        Assert.False(turn.IsMine);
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

#pragma warning disable RASK014 // a test-defined component has no generated factory
    private sealed class Picker : Component, IDeferredBind
    {
        public bool? Live => null;

        protected override Component? Render() => null;
    }
#pragma warning restore RASK014
}
