using Rask.Testing;

namespace UiTests;

/// <summary>
///     A control in a row of its own says what the page says of that row, though the row keeps the control it had: also what is written by a step that is no
///     property, as a select's rows. One more row, one less, one moved, one made and thrown away: none shows another's.
/// </summary>
public sealed partial class KeyedRowTests : ComponentTest
{
    private static readonly Held _held = new();

    private static readonly Dictionary<string, Func<string, Component>> Every = new(StringComparer.Ordinal)
    {
        ["Select"] = static said => Ui.Select.Items([said]),
        ["Select over a member"] = static said => Ui.Select.Bind(() => _held.Name).Items([said]),
        ["Combobox"] = static said => Ui.Combobox.Items([said]),
        ["Combobox over a member"] = static said => Ui.Combobox.Bind(() => _held.Name).Items([said]),
        ["ToggleGroup"] = static said => Ui.ToggleGroup.Value(said)[Ui.ToggleGroupItem.Value("a1")["1"], Ui.ToggleGroupItem.Value("b1")["2"], Ui.ToggleGroupItem.Value("c1")["3"]],
        ["Slider"] = static said => Ui.Slider.Value(said[0] - 'a' + said[1]),
        ["Accordion"] = static said => Ui.Accordion.Value(said)[Ui.AccordionItem.Value(said)[Ui.AccordionTrigger["T"], Ui.AccordionContent[said]]],
        ["Calendar"] = static said => Ui.Calendar.Month(new DateOnly(2026, 5, 1)).DayButton(day => Ui.CalendarDayButton[said + day.Day]),
        ["Calendar over a member"] = static said => Ui.Calendar.Bind(() => _held.Day).Month(new DateOnly(2026, 5, 1)).DayButton(day => Ui.CalendarDayButton[said + day.Day]),
    };

    public static TheoryData<string> Controls => [.. Every.Keys];

    [Theory]
    [MemberData(nameof(Controls))]
    public void It_says_what_the_page_says_now(string control)
    {
        var said = "1";
        var page = Render(() => Rows(control, ["a", "b", "c"], said));

        said = "2";
        page.Render();

        AssertRows(page, control, ["a", "b", "c"], said);
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public void A_row_gone_one_more_and_one_moved_each_say_their_own(string control)
    {
        string[] rows = ["a", "b", "c"];
        var page = Render(() => Rows(control, rows, "1"));

        foreach (var next in new string[][] { ["b", "c"], ["b", "d", "c"], ["c", "d", "b"], ["e"], ["a", "e"] })
        {
            rows = next;
            page.Render();
            AssertRows(page, control, rows, "1");
        }
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public void One_made_and_thrown_away_or_written_before_the_rows_takes_nothing_from_them(string control)
    {
        string[] rows = [];
        var before = true;
        var page = Render(() =>
        {
            foreach (var _ in new[] { "a", "b" })
            {
                Component thrown = Every[control]("x9");
                Assert.NotNull(thrown);
            }

            return Div[before ? Div.Class("before")[Every[control]("y9")] : null, Rows(control, rows, "1")];
        });

        foreach (var (next, stands) in new (string[], bool)[] { (["a"], true), (["a", "b"], true), (["b", "a", "c"], false), (["c"], true) })
        {
            (rows, before) = (next, stands);
            page.Render();
            AssertRows(page, control, rows, "1");
        }
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public void One_keyed_itself_after_its_steps_says_its_own(string control)
    {
        string[] rows = ["a", "b"];
#pragma warning disable RASK022 // the key is on the control itself, which is what is asked here
        var page = Render(() => Div[rows.Select(row => (Component)Div.Class("row-" + row)[Every[control](row + "1").Key(row)])]);
#pragma warning restore RASK022

        rows = ["b", "c", "a"];
        page.Render();

        foreach (var row in rows)
        {
            Assert.Equal(Alone(control, row + "1"), Drawn(page.Find(".row-" + row)));
        }
    }

    private static Component Rows(string control, string[] rows, string said) =>
        Markup.Div[rows.Select(row => (Component)Markup.Div.Key(row).Class("row-" + row)[Every[control](row + said)])];

    private void AssertRows(Rendered page, string control, string[] rows, string said)
    {
        foreach (var row in rows)
        {
            Assert.Equal(Alone(control, row + said), Drawn(page.Find(".row-" + row)));
        }
    }

    private string Alone(string control, string said) => Drawn(Render(() => Div.Class("alone")[Every[control](said)]).Find(".alone"));

    // What it shows and holds; not its ids, which say which instance drew it.
    private static string Drawn(HtmlNode node) =>
        string.Join(' ', node.DescendantsAndSelf().Skip(1).Select(static n => n.Tag + ":" + n.Attribute("value") + ":" + n.Attribute("aria-pressed") + ":" + n.Attribute("open"))) + " " + node.TextContent;

    private sealed class Held
    {
        public string Name { get; set; } = "";

        public DateOnly? Day { get; set; }
    }
}
