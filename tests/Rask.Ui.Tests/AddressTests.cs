using Rask.Core.Routing;
using Rask.Testing;

namespace UiTests;

/// <summary>Controls of the kit over members of the page's address.</summary>
[Route("/ui-tests/crates")]
public sealed partial class CratesPage : Component
{
    [QueryParam] public string? Name { get; set; }
    [QueryParam] public Kind Kind { get; set; }
    [QueryParam] public bool Dry { get; set; }
    [QueryParam] public DateOnly? Day { get; set; }
    [QueryParam] public Guid? Depot { get; set; }

    protected override Component? Render() => Div[
        Ui.Field.Bind(() => Name),
        Ui.Field.Bind(() => Kind),
        Ui.Field.Bind(() => Dry),
        Ui.Calendar.Bind(() => Day),
        Ui.Combobox.Bind(() => Depot).Items(new Depots())
    ];
}

/// <summary>A control over a <c>[QueryParam]</c> member is the filter: what is chosen or typed moves the address with no word for it.</summary>
public sealed partial class AddressTests : MarkupTest
{
    private readonly Rendered _page = Into(Rendered.Visit("/ui-tests/crates?day=2026-03-04"));

    [Fact]
    public async Task What_is_typed_moves_the_address()
    {
        await _page.Type("oak").Into("Name");

        _page.IsAt("/ui-tests/crates?day=2026-03-04&name=oak");
    }

    [Theory]
    [InlineData("#f-kind-list [role=\"option\"]:has-text(\"Box\")", "&kind=box")]
    [InlineData("#f-depot-list [role=\"option\"]", "&depot=11111111-1111-1111-1111-111111111111")]
    public async Task What_is_picked_moves_the_address(string pressed, string added)
    {
        await _page.On(pressed).Click();

        _page.IsAt("/ui-tests/crates?day=2026-03-04" + added);
    }

    [Fact]
    public async Task A_box_ticked_moves_the_address()
    {
        await _page.Check("Dry");

        _page.IsAt("/ui-tests/crates?day=2026-03-04&dry=true");
    }

    // The browser turns the months, and says the day pressed by the calendar's own field.
    [Fact]
    public async Task A_day_pressed_moves_the_address()
    {
        await _page.On("#f-day > input").Raise("change", "{\"value\":\"2026-03-05\"}");

        _page.IsAt("/ui-tests/crates?day=2026-03-05");
    }
}
