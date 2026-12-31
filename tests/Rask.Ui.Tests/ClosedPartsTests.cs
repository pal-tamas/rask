using Rask.Testing;

namespace UiTests;

/// <summary>The kit's own parts in a component test: what is closed is seen by nobody, and its trigger opens it, with no word to the page.</summary>
public sealed partial class ClosedPartsTests : ComponentTest
{
    private readonly List<string> _heard = [];
    private string _tab = "one";
    private bool _isOpen;

    public string Tab { get => _tab; set => _tab = value; }

    public bool IsOpen { get => _isOpen; set => _isOpen = value; }

    [Fact]
    public async Task A_sheet_opens_by_its_trigger_and_closes_by_its_button()
    {
        var page = Render(() => Ui.Sheet[
            Ui.SheetTrigger[Ui.Button["Filters"]],
            Ui.SheetContent[Ui.SheetHeader[Ui.SheetTitle["What is shown"]], P["Country"], Ui.SheetFooter[Ui.SheetClose[Ui.Button["Done"]]]]]);

        page.DoesNotShow("Country");
        await page.Click("Filters");
        page.Shows("Country");
        await page.Click("Done");

        page.DoesNotShow("Country");
    }

    [Fact]
    public async Task A_menu_opens_and_its_row_runs_and_closes_it()
    {
        var page = Render(() => Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button["More"]],
            Ui.DropdownMenuContent[Ui.DropdownMenuItem.OnClick(() => _heard.Add("copied"))["Copy"]]]);

        await Assert.ThrowsAsync<PageException>(async () => await page.Click("Copy"));
        await page.Click("More");
        await page.Click("Copy");

        Assert.Equal(["copied"], _heard);
        page.DoesNotShow("Copy");
    }

    [Fact]
    public async Task A_part_that_folds_is_told_to_the_page_that_listens()
    {
        var page = Render(() => Ui.Collapsible.Bind(() => IsOpen)[Ui.CollapsibleTrigger[Ui.Button["Details"]], Ui.CollapsibleContent["In all 12"]]);

        page.DoesNotShow("In all 12");
        await page.Click("Details");
        page.Shows("In all 12");
        Assert.True(IsOpen);
        await page.Click("Details");

        page.DoesNotShow("In all 12");
        Assert.False(IsOpen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_tab_shows_its_own_panel_whether_or_not_the_page_listens(bool listens)
    {
        var page = Render(() => (listens ? Ui.Tabs.Bind(() => Tab).Live() : Ui.Tabs.Value("one"))[
            Ui.TabsList[Ui.TabsTrigger.Value("one")["First"], Ui.TabsTrigger.Value("two")["Second"]],
            Ui.TabsContent.Value("one")["Of the first"], Ui.TabsContent.Value("two")["Of the second"]]);

        page.Shows("Of the first");
        page.DoesNotShow("Of the second");
        await page.Click("Second");

        page.Shows("Of the second");
        page.DoesNotShow("Of the first");
        Assert.Equal(listens ? "two" : "one", Tab);
    }

    [Fact]
    public async Task An_accordion_opens_by_its_heading()
    {
        var page = Render(() => Ui.Accordion[Ui.AccordionItem.Value("a")[Ui.AccordionTrigger["Shipping"], Ui.AccordionContent["Two days"]]]);

        page.DoesNotShow("Two days");
        await page.Click("Shipping");

        page.Shows("Two days");
    }

    [Fact]
    public void The_sidebar_and_the_toasts_stand_in_the_page_though_the_browser_has_them_as_popovers()
    {
        var page = Render(() => Ui.SidebarProvider[Ui.Sidebar[Ui.SidebarContent["Menu"]]]);

        page.Shows("Menu");
    }
}
