using Rask.Testing;

namespace UiTests;

public sealed class Clerk
{
    public string Name { get; } = "Ada";
}

/// <summary>An app's own over any model: a heading it must have, a note it may, and a service it is given.</summary>
public sealed partial class Sheet<T>(Rask.Core.Routing.RouteState route) : Component where T : class
{
    private Func<T, Component?> _fields = static _ => null;

    public required T Model { get; set; }
    public required string Heading { get; set; }
    public required int Level { get; set; }
    public string? Note { get; set; }
    public bool? Wide { get; set; }
    public string? Class { get; set; }

    public Sheet<T> this[Func<T, Component?> fields]
    {
        get
        {
            _fields = fields;
            return this;
        }
    }

    protected override Component? Render() =>
        Div.Class(Class)[$"{Heading} {Level} {Note} {Wide} {route is not null} ", _fields(Model)];
}

/// <summary>A chain over a type it learns from one of its steps may open with any other.</summary>
public sealed partial class ParkedStepTests : ComponentTest
{
    private readonly Clerk _clerk = new();

    [Fact]
    public void Every_order_of_the_steps_builds_the_same()
    {
        Func<Component?>[] chains =
        [
            () => Sheet.Model(_clerk).Heading("Change").Level(2).Note("n").Wide().Class("a", null, "b")[c => P[c.Name]],
            () => Sheet.Heading("Change").Model(_clerk).Level(2).Note("n").Wide().Class("a b")[c => P[c.Name]],
            () => Sheet.Level(2).Heading("Change").Note("n").Model(_clerk).Wide().Class("a b")[c => P[c.Name]],
            () => Sheet.Class("a", null, "b").Wide().Note("n").Heading("Change").Level(2).Model(_clerk)[c => P[c.Name]],
            () => Sheet.Key(7).Note("n").Level(2).Wide(true).Model(_clerk).Heading("Change").Class("a b")[c => P[c.Name]],
        ];

        var drawn = chains.Select(chain => Rendered.Render(chain).Html).ToList();

        Assert.All(drawn, html => Assert.Contains(">Change 2 n True True <p>Ada</p></div>", html, StringComparison.Ordinal));
    }

    // Nothing of it says its type, so the call does.
    [Fact]
    public void A_component_no_step_of_which_names_its_type_is_opened_by_stating_it()
    {
        var page = Rendered.Render(() => TypeNote.Of<Clerk>().Words("hand"));

        Assert.Contains("<i>hand Clerk</i>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_left_out_is_its_default()
    {
        var page = Rendered.Render(() => Sheet.Heading("Change").Level(1).Model(_clerk)[c => null]);

        Assert.Contains("Change 1   True ", page.Html, StringComparison.Ordinal);
    }

    // The parked step is the same component from one drawing to the next.
    [Fact]
    public async Task A_component_opened_by_its_heading_keeps_what_it_holds()
    {
        var page = Render(new Desk());

        await page.On("#add").Click();
        await page.On("#add").Click();

        Assert.Contains("<b>2</b>", page.Html, StringComparison.Ordinal);
    }
}

public sealed partial class Desk : Component
{
    private readonly Clerk _clerk = new();

    protected override Component? Render() => Tally.Heading("t").Model(_clerk);
}

public sealed partial class Tally<T> : Component where T : class
{
    private int _count;

    public required T Model { get; set; }
    public required string Heading { get; set; }

    protected override Component? Render() => Div[Button.Id("add").OnClick(() => _count++)["+"], B[_count]];
}

public sealed partial class TypeNote<T> : Component
{
    public required string Words { get; set; }

    protected override Component? Render() => I[$"{Words} {typeof(T).Name}"];
}
