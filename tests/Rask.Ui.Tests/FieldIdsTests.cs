using Rask.Testing;

namespace UiTests;

/// <summary>What a list is narrowed by, in a sheet behind a button.</summary>
public sealed partial class NoteFilter : Component
{
    private readonly Fee _filter = new();

    protected override Component? Render() => Ui.Sheet.Id("filters")[Ui.SheetTrigger[Ui.Button["Filters"]], Ui.SheetContent[Ui.Field.Bind(() => _filter.Note)]];
}

/// <summary>A form that asks the same.</summary>
public sealed partial class NoteForm : Component
{
    private readonly Fee _fee = new();

    protected override Component? Render() => Div.Id("form")[Ui.Field.Bind(() => _fee.Note)];
}

/// <summary>A field keeps the id it was first given: another part of the page that comes in later, before it or after it, and asks the same member takes the next.</summary>
public sealed partial class FieldIdsTests : ComponentTest
{
    private static (string? Input, string? Label) Ids(Rendered page, string within) =>
        (page.Find(within + " input").Attribute("id"), page.Find(within + " label").Attribute("for"));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_keeps_its_id_as_another_with_the_same_member_comes_in(bool before)
    {
        var filters = false;
        var page = Render(() => Div[
            Ui.Button.Id("more").OnClick(() => filters = true)["More"],
            filters && before ? NoteFilter : null,
            NoteForm,
            filters && !before ? NoteFilter : null]);
        var alone = Ids(page, "#form");

        await page.On("#more").Click();
        page.Render();

        Assert.Equal(("f-note", "f-note"), alone);
        Assert.Equal(alone, Ids(page, "#form"));
        Assert.Equal(("f-note-2", "f-note-2"), Ids(page, "#filters"));
    }
}
