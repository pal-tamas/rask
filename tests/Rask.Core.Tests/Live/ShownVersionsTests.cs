#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Reflection;
using Rask.Core.Messaging;
using Rask.Core.Querying;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

/// <summary>
///     What a page showed is what an entry its event calls with no version asks (<see cref="PageVersions.Page" />): the rows
///     its queries drew — the handler's own component first, then its ancestors, then the rest of the page — what its hooks,
///     query lambdas and handlers loaded by hand, and its own saves until it shows them. A refusal reads the page's queries
///     again and offers a reload of what was loaded by hand. Asked here as Rask.Data asks it, with no database.
/// </summary>
public sealed class ShownVersionsTests
{
    [Fact]
    public async Task A_handler_asks_the_version_its_components_query_showed_and_nothing_for_an_id_it_never_showed()
    {
        var list = new CrateList([new CrateRead(2, new RowVersion(3))]);
        var page = Rendered.Render(list);
        page.Shows("crate 2");

        await page.Click("Ask");

        Assert.Equal([new RowVersion(3), null], list.Answers);
    }

    [Fact]
    public async Task The_handlers_own_component_answers_before_the_list_behind_it()
    {
        var dialog = new CrateList([new CrateRead(2, new RowVersion(4))], label: "dialog");
        var page = Rendered.Render(new Over(new CrateList([new CrateRead(2, new RowVersion(5))], label: "list"), dialog));
        page.Shows("dialog 2");

        await page.Click("Ask dialog");

        Assert.Equal(new RowVersion(4), dialog.Answers[0]);
    }

    [Fact]
    public async Task A_handler_that_asks_while_the_page_is_drawn_on_another_thread_is_answered_by_the_page_its_reader_has()
    {
        var button = new AskingButton();
        var held = new HeldRender();
        var dialog = new CrateList([new CrateRead(2, new RowVersion(4))], label: "dialog", inside: button);
        var page = Rendered.Render(new OverHeld(held, dialog, new CrateList([new CrateRead(2, new RowVersion(5))], label: "list")));
        page.Shows("list 2");
        var press = PressAsync(page, "Ask from inside");

        // The walk has cleared what the page's root wrote last time and has not come to the dialog again.
        held.Hold();
        var drawn = Task.Run(page.Render, TestContext.Current.CancellationToken);
        held.WaitUntilReached();
        button.Go.SetResult();
        var answers = await button.Answers.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        held.Release();
        await drawn;
        await press;

        Assert.Equal((new RowVersion(4), new RowVersion(4)), answers);
    }

    [Fact]
    public async Task The_pages_own_save_is_answered_until_the_page_shows_it_and_a_hook_asks_nothing()
    {
        var list = new CrateList([new CrateRead(2, new RowVersion(3))]);
        var page = Rendered.Render(list);
        page.Shows("crate 2");

        await page.Click("Save");
        await page.Click("Ask");

        Assert.Equal(new RowVersion(6), list.Answers[0]);
        Assert.Null(list.AskedInHook);
    }

    [Fact]
    public async Task A_load_by_hand_is_shown_from_a_hook_at_once_and_from_a_handler_once_it_ended()
    {
        var editor = new CrateEditor();
        var page = Rendered.Render(editor);
        page.Shows("editor");

        await page.Click("Load");
        await page.Click("Ask");

        Assert.Equal([null, new RowVersion(8), new RowVersion(2)], editor.Answers);
    }

    [Fact]
    public async Task A_load_inside_a_querys_lambda_is_what_the_query_shows()
    {
        var page = new LoadingQuery();
        var rendered = Rendered.Render(page);
        rendered.Shows("loaded");

        await rendered.Click("Ask");

        Assert.Equal(new RowVersion(5), page.Answer);
    }

    [Fact]
    public async Task A_projected_row_is_shown_by_its_own_version_when_its_query_reads_that_aggregate_alone()
    {
        var alone = new ProjectedList(new QuerySite([typeof(Crate)], null));
        var several = new ProjectedList(new QuerySite([typeof(Crate), typeof(Shelf)], null));
        var first = Rendered.Render(alone);
        var second = Rendered.Render(several);
        first.Shows("line 2");
        second.Shows("line 2");

        await first.Click("Ask");
        await second.Click("Ask");

        Assert.Equal((new RowVersion(7), (RowVersion?)null), (alone.Answer, several.Answer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refusal_reads_the_pages_queries_again_and_the_toasts_reload_runs_the_hand_loads_again(bool ofManyRows)
    {
        using var toasts = Toast.Fake();
        var editor = new CrateEditor(ofManyRows ? new SomeRows() : new Stale("Someone changed this meanwhile.") { Reread = true });
        var page = Rendered.Render(editor);
        page.Shows("editor");
        var mounts = editor.Mounts;

        await page.Click("Refuse");
        var toast = Last(toasts);
        await toast.Action!.Run.Invoke();
        page.Shows("editor");

        Assert.Equal("Someone changed this meanwhile.", toast.Message);
        Assert.Equal(mounts + 1, editor.Mounts);
        Assert.Equal(new RowVersion(12), editor.Answers[^1]);
    }

    // Pressed now, and awaited later: a click begins as it is awaited.
    private static async Task PressAsync(Rendered page, string button) => await page.Click(button);

    private static ToastMessage Last(ToastFake toasts) =>
        ((List<ToastMessage>)typeof(ToastFake).GetField("_shown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(toasts)!)[^1];

    // A site that names what it reads, as the generator's do: a query of unknown reads is read again on every save, and
    // the tests beside these that ask which queries read their own types would find it too.
    private static readonly QuerySite ReadsCrates = new([typeof(Crate)], null);

    private static RowVersion? Ask(object key) => PageVersions.Page?.Shown(typeof(Crate), typeof(CrateRead), key);

    private sealed class Crate;

    private sealed class Shelf;

    private sealed record CrateRead(int Id, RowVersion Version);

    private sealed record CrateLine(int Id, RowVersion Version, string Label);

    /// <summary>A list of crates, and buttons that ask what it showed and save as Rask.Data would.</summary>
    private sealed partial class CrateList(List<CrateRead> rows, string label = "crate", Component? inside = null) : Component
    {
        public List<RowVersion?> Answers { get; } = [];

        public RowVersion? AskedInHook { get; private set; } = new RowVersion(-1);

        private Query<List<CrateRead>> Rows => Query(ReadsCrates, _ => Task.FromResult(rows));

        protected override Task OnMount()
        {
            AskedInHook = Ask(2);
            return Task.CompletedTask;
        }

        protected override Component? Render() => Div[
            P[Rows.Data is { } shown ? string.Join(",", shown.Select(r => $"{label} {r.Id}")) : "loading"],
            Button.OnClick(() =>
            {
                Answers.Add(Ask(2));
                if (label == "crate")
                {
                    Answers.Add(Ask(9));
                }
            })[label == "crate" ? "Ask" : "Ask " + label],
            Button.OnClick(() => PageVersions.Page!.Saved(typeof(Crate), 2, new RowVersion(6)))["Save"],
            inside
        ];
    }

    /// <summary>A button in a component of its own, whose handler asks once it is told to: what the write and the delete are checked against.</summary>
    private sealed partial class AskingButton : Component
    {
        public TaskCompletionSource Go { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<(RowVersion?, RowVersion?)> Answers { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Component? Render() => Button.OnClick(async () =>
        {
            try
            {
                await Go.Task.ConfigureAwait(false);
                Answers.SetResult((Ask(2), PageVersions.Page?.ShownToDelete(typeof(Crate), typeof(CrateRead), 2, held: null)?.Version));
            }
            catch (Exception error)
            {
                Answers.SetException(error);
            }
        })["Ask from inside"];
    }

    /// <summary>A component whose render stops half-way through the page's walk until it is let go.</summary>
    private sealed partial class HeldRender : Component
    {
        private readonly ManualResetEventSlim _reached = new();
        private readonly ManualResetEventSlim _go = new(initialState: true);

        protected override bool BypassRenderCache => true;

        public void Hold()
        {
            _reached.Reset();
            _go.Reset();
        }

        public void WaitUntilReached() => Assert.True(_reached.Wait(TimeSpan.FromSeconds(10)), "the walk never came to the held component");

        public void Release() => _go.Set();

        protected override Component? Render()
        {
            _reached.Set();
            _go.Wait(TimeSpan.FromSeconds(20));
            return P["held"];
        }
    }

    /// <summary>The held component, then a dialog and the list behind it, drawn anew at every walk.</summary>
    private sealed partial class OverHeld(HeldRender held, CrateList dialog, CrateList list) : Component
    {
        protected override bool BypassRenderCache => true;

        protected override Component? Render() => Div[held, dialog, list];
    }

    /// <summary>A list with a dialog over it, each showing the crate at a version of its own.</summary>
    private sealed partial class Over(CrateList list, CrateList dialog) : Component
    {
        protected override Component? Render() => Div[list, dialog];
    }

    /// <summary>A component that loads a crate by hand: in its hook, and in a handler; and one handler refused over it.</summary>
    private sealed partial class CrateEditor(Exception? refusal = null) : Component
    {
        private int _version = 2;

        public List<RowVersion?> Answers { get; } = [];

        public int Mounts { get; private set; }

        protected override Task OnMount()
        {
            Mounts++;
            PageVersions.Page!.Loaded(typeof(Crate), 1, new RowVersion(_version));
            return Task.CompletedTask;
        }

        protected override Component? Render() => Div[
            P["editor"],
            Button.OnClick(() =>
            {
                PageVersions.Page!.Loaded(typeof(Crate), 4, new RowVersion(8));
                Answers.Add(Ask(4));
            })["Load"],
            Button.OnClick(() =>
            {
                Answers.Add(Ask(4));
                Answers.Add(Ask(1));
            })["Ask"],
            Button.OnClick(Refuse)["Refuse"]
        ];

        // As Rask.Data refuses a write checked against what the page showed: the page is told, and the refusal says so.
        private Task Refuse()
        {
            _version = 12;
            PageVersions.Page!.Refused(typeof(Crate), 1, new RowVersion(12));
            Answers.Add(Ask(1));
            return Task.FromException(refusal!);
        }
    }

#pragma warning disable CA1710, S3376, RCS1194 // a refusal, named by what it says
    /// <summary>Rows refused together, one of them changed since the page showed it.</summary>
    private sealed class SomeRows : UnprocessableContent
#pragma warning restore CA1710, S3376, RCS1194
    {
        public override string Sentence => "Someone changed this meanwhile.";

        internal override bool Reread => true;
    }

    /// <summary>A query whose lambda loads a crate by hand, as UpdateRequest.Of does.</summary>
    private sealed partial class LoadingQuery : Component
    {
        public RowVersion? Answer { get; private set; }

        private Query<string> Loaded => Query(ReadsCrates, _ =>
        {
            PageVersions.Page!.Loaded(typeof(Crate), 3, new RowVersion(5));
            return Task.FromResult("loaded");
        });

        protected override Component? Render() => Div[P[Loaded.Data ?? "loading"], Button.OnClick(() => Answer = Ask(3))["Ask"]];
    }

    /// <summary>Rows of the page's own projected with their version, under a site that says what the query reads.</summary>
    private sealed partial class ProjectedList(QuerySite site) : Component
    {
        public RowVersion? Answer { get; private set; }

        private Query<List<CrateLine>> Lines => Query(site, _ => Task.FromResult<List<CrateLine>>([new CrateLine(2, new RowVersion(7), "line 2")]));

        protected override Component? Render() =>
            Div[P[Lines.Data is { } lines ? lines[0].Label : "loading"], Button.OnClick(() => Answer = Ask(2))["Ask"]];
    }
}
