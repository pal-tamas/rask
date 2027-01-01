using Rask.Testing;
using static UiTests.Companies;

namespace UiTests;

/// <summary>A list in a sheet, a dialog, a drawer or a popover asks for no rows until that is opened: counted by what the source was asked.</summary>
public sealed partial class ListsInPanelsTests : ComponentTest
{
    private const string Shut = "[data-rask-list-shut]";

    private readonly Companies _companies = new(200);
    private readonly Freight _order = new();

    private static int Rows(Rendered page) => page.FindAll("[data-rask-list-text]").Count;

    // What the browser says once the panel around the list is open (rask-hooks/list.ts).
    private static Task Opened(Rendered page) => page.On(Shut).Raise("input", "{\"value\":\"1\"}");

    private Component Field(string kind) => kind switch
    {
        "button" => Ui.Combobox.Bind(() => _order.Company).Items(_companies.Source())[Ui.ComboboxTrigger[Ui.ComboboxValue], Ui.ComboboxContent[Ui.ComboboxInput, Ui.ComboboxList]],
        "several" => Ui.Combobox.Bind(() => _order.Stops).Items(_companies.Source()),
        _ => Ui.Combobox.Bind(() => _order.Company).Items(_companies.Source()),
    };

    private Component Panel(string panel, Component inside) => panel switch
    {
        "sheet" => Ui.Sheet[Ui.SheetTrigger[Ui.Button["Filters"]], Ui.SheetContent[inside]],
        "dialog" => Ui.Dialog[Ui.DialogTrigger[Ui.Button["Filters"]], Ui.DialogContent[inside]],
        "drawer" => Ui.Drawer[Ui.DrawerTrigger[Ui.Button["Filters"]], Ui.DrawerContent[inside]],
        _ => Ui.Popover[Ui.PopoverTrigger[Ui.Button["Filters"]], Ui.PopoverContent[inside]],
    };

    [Theory]
    [InlineData("sheet", "combobox")]
    [InlineData("sheet", "button")]
    [InlineData("sheet", "several")]
    [InlineData("dialog", "combobox")]
    [InlineData("drawer", "combobox")]
    [InlineData("popover", "combobox")]
    public async Task It_reads_nothing_while_the_panel_is_shut_and_once_as_it_opens(string panel, string kind)
    {
        var page = Render(() => Panel(panel, Field(kind)));
        page.Render();
        var (askedShut, drawnShut) = (_companies.Asked.Count, Rows(page));

        await Opened(page);
        page.Render();

        Assert.Equal((0, 0), (askedShut, drawnShut));
        Assert.Single(_companies.Asked);
        Assert.NotEqual(0, Rows(page));
        Assert.Empty(page.FindAll(Shut));
    }

    [Fact]
    public async Task A_value_held_in_a_shut_panel_waits_for_its_name_and_has_it_once_the_panel_opens()
    {
        _order.Company = 150;
        var page = Render(() => Panel("sheet", Field("combobox")));
        var shut = page.Find("[role=\"combobox\"]");

        await Opened(page);

        Assert.Equal("Loading...", shut.Attribute("placeholder"));
        Assert.Equal("150", Assert.Single(_companies.Asked).Picked);
        Assert.Equal(NameOf(150), page.Find("[role=\"combobox\"]").Attribute("value"));
    }

    [Fact]
    public void A_panel_the_page_draws_open_reads_at_once()
    {
        var page = Render(() => Ui.Sheet[Ui.SheetContent[Field("combobox")]]);

        Assert.Single(_companies.Asked);
        Assert.Empty(page.FindAll(Shut));
    }

    [Fact]
    public async Task A_panel_the_page_opens_later_reads_as_it_does()
    {
        var open = false;
        var page = Render(() => Div[Ui.Button.Id("open").OnClick(() => open = true)["Open"], Ui.Sheet.Open(open)[Ui.SheetContent[Field("combobox")]]]);
        var shut = _companies.Asked.Count;

        await page.On("#open").Click();

        Assert.Equal((0, 1), (shut, _companies.Asked.Count));
    }

    [Fact]
    public void A_popover_in_an_open_sheet_still_waits_and_so_does_an_open_dialog_in_a_shut_one()
    {
        var popover = Render(() => Ui.Sheet[Ui.SheetContent[Panel("popover", Field("combobox"))]]);
        var dialog = Render(() => Panel("sheet", Ui.Dialog.Open(true)[Ui.DialogContent[Field("combobox")]]));

        Assert.Empty(_companies.Asked);
        Assert.Single(popover.FindAll(Shut));
        Assert.Single(dialog.FindAll(Shut));
    }

    [Fact]
    public void A_list_in_no_panel_reads_at_once()
    {
        Render(() => Field("combobox"));

        Assert.Single(_companies.Asked);
    }
}
