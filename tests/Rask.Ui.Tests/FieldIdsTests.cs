using Rask.Testing;

namespace UiTests;

/// <summary>A field keeps the id it was first given: one that comes in later above it, asking the same member, takes the next.</summary>
public sealed partial class FieldIdsTests : ComponentTest
{
    private readonly Fee _filter = new(), _fee = new();
    private bool _filters;

    private static string Input(Rendered page, string within) => page.Find(within + " input").Attribute("id")!;

    [Fact]
    public async Task A_forms_field_keeps_its_id_as_a_shut_sheet_with_the_same_member_appears_before_it()
    {
        var page = Render(() => Div[
            Ui.Button.Id("more").OnClick(() => _filters = true)["More"],
            _filters ? Ui.Sheet.Id("filters")[Ui.SheetTrigger[Ui.Button["Filters"]], Ui.SheetContent[Ui.Field.Bind(() => _filter.Note)]] : null,
            Div.Id("form")[Ui.Field.Bind(() => _fee.Note)]]);
        var alone = Input(page, "#form");

        await page.On("#more").Click();
        page.Render();

        Assert.Equal(("f-note", "f-note"), (alone, Input(page, "#form")));
        Assert.Equal("f-note", page.Find("#form label").Attribute("for"));
        Assert.Equal("f-note-2", Input(page, "#filters"));
        Assert.Equal("f-note-2", page.Find("#filters label").Attribute("for"));
    }
}
