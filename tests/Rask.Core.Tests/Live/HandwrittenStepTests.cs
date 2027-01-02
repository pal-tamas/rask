using Entries = RaskEntriesRask_Core_Tests;

#pragma warning disable RASK014 // the test owns the page it renders; there is no parent to build it

namespace Rask.Core.Tests.Live;

/// <summary>
///     A step an app writes by hand, a method or an indexer that keeps what it is told in a private field, says what the chain says as a property does: wherever
///     the component ends up, and only for as long as the page says it.
/// </summary>
public sealed partial class HandwrittenStepTests
{
    // A page asked its rows' details once to learn whether there are any, threw them away, and asked again for the row that is open: the table in it was empty.
    [Fact]
    public void A_table_in_a_keyed_row_is_drawn_whole_though_the_same_one_was_made_before_and_thrown_away()
    {
        var page = Rendered.Render(new PeekingPage());

        page.Instance.Change(() => page.Instance.Open.Add("a"));
        page.Render();

        Assert.Equal("a1a2", page.Find("[data-rask-key=\"a-details\"]").TextContent);

        page.Instance.Change(() => page.Instance.Open.Add("b"));
        page.Render();

        Assert.Equal("a1a2", page.Find("[data-rask-key=\"a-details\"]").TextContent);
        Assert.Equal("b1b2", page.Find("[data-rask-key=\"b-details\"]").TextContent);
    }

    [Fact]
    public void What_the_page_says_now_is_what_the_kept_row_draws()
    {
        var page = Rendered.Render(new PeekingPage { Peeks = false });
        page.Instance.Change(() => page.Instance.Open.Add("a"));
        page.Render();

        page.Instance.Change(() => page.Instance.Suffix = "!");
        page.Render();

        Assert.Equal("a1!a2!", page.Find("[data-rask-key=\"a-details\"]").TextContent);
    }

    [Fact]
    public void A_step_left_out_is_gone_and_what_the_component_holds_itself_stays()
    {
        var page = Rendered.Render(new CaptionPage());
        Assert.Equal("1 Captioned", page.TextOf("p"));

        page.Instance.Change(() => page.Instance.Captioned = false);
        page.Render();

        Assert.Equal("2 none", page.TextOf("p"));
    }

    // A list renamed and sorted anew: "delete" on Ann's row deleted Bob.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_handler_told_by_hand_acts_on_its_own_row_after_the_rows_changed_places(bool keyOnTheMenu)
    {
        var page = Rendered.Render(new People { KeyOnTheMenu = keyOnTheMenu });

        foreach (var names in new string[][] { ["Bob", "Ann", "Cid"], ["Cid", "Bob", "Ann"], ["Ann", "Dan", "Cid", "Bob"] })
        {
            page.Instance.Change(() => page.Instance.Names = names);
            page.Render();
            foreach (var name in names)
            {
                await page.On($".row-{name} button").Click();
                Assert.Equal(name, page.Instance.Removed);
            }
        }
    }

    public sealed partial class People : Component
    {
        public string[] Names { get; set; } = ["Ann", "Bob", "Cid"];

        public string? Removed { get; private set; }

        public bool KeyOnTheMenu { get; init; }

        public void Change(Action change) => change();

        protected override bool BypassRenderCache => true;

        protected override Component? Render() => Ul[Names.Select(name => (Component)Li.Key(name).Class("row-" + name)[
            KeyOnTheMenu ? HandMenu.Remove(() => Remove(name)).Key(name) : HandMenu.Remove(() => Remove(name))])];

        private Task Remove(string name)
        {
            Removed = name;
            return Task.CompletedTask;
        }
    }

    public sealed partial class HandMenu : Component
    {
        private Func<Task>? _remove;

        public HandMenu Remove(Func<Task> remove)
        {
            _remove = remove;
            return this;
        }

        protected override Component? Render() => Button.OnClick(_remove)["Delete"];
    }

    public sealed partial class PeekingPage : Component
    {
        public HashSet<string> Open { get; } = new(StringComparer.Ordinal);

        public bool Peeks { get; init; } = true;

        public string Suffix { get; set; } = "";

        public void Change(Action change) => change();

        protected override bool BypassRenderCache => true;

        protected override Component? Render() => Div[new[] { "a", "b" }.SelectMany(Rows)];

        private Component Details(string row) => Div[HandTable.Of(new[] { row + "1", row + "2" })[cell => cell + Suffix]];

        private IEnumerable<Component> Rows(string row)
        {
            yield return P.Key(row)[Peeks && Details(row) is not null ? "+" : "-"];
            if (Open.Contains(row))
            {
                yield return Section.Key(row + "-details")[Details(row)];
            }
        }
    }

    public sealed partial class HandTable<T> : Component
    {
        private Func<T, string>? _cell;

        public required IReadOnlyList<T> Of { get; set; }

        public Component this[Func<T, string> cell]
        {
            get
            {
                _cell = cell;
                return this;
            }
        }

        protected override Component? Render() => _cell is null ? null : Ul[Of.Select((item, i) => Li.Key(i)[_cell(item)])];
    }

    public sealed partial class CaptionPage : Component
    {
        public bool Captioned { get; set; } = true;

        public void Change(Action change) => change();

        protected override bool BypassRenderCache => true;

        protected override Component? Render() => Div[Captioned ? Told.Caption("Captioned") : (Component)Told];
    }

    public sealed partial class Told : Component
    {
        private string _caption = "none";
        private int _drawn;

        public Told Caption(string caption)
        {
            _caption = caption;
            return this;
        }

        protected override Component? Render() => P[$"{++_drawn} {_caption}"];
    }
}
