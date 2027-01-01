using Rask.Testing;

namespace UiTests;

/// <summary>The kit's own parts in a component test: what is closed is seen by nobody, and its trigger opens it, with no word to the page.</summary>
public sealed partial class ClosedPartsTests : ComponentTest
{
    private readonly List<string> _heard = [];
    private string _tab = "one";
    private bool _isOpen;

    public List<string> Marks { get; set; } = [];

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

    // Its rows are read as the sheet opens, and not before: nobody has to know it, a press on the button and one on the list are all a reader does.
    [Fact]
    public async Task A_list_in_a_sheet_has_its_rows_once_the_sheet_is_open()
    {
        var companies = new Companies(20);
        var order = new Freight();
        var page = Render(() => Ui.Sheet[
            Ui.SheetTrigger[Ui.Button["Filters"]],
            Ui.SheetContent[Ui.Field.Bind(() => order.Company)[Ui.FieldLabel["Company"], Ui.Combobox.Items(companies.Source())]]]);
        var shut = companies.Asked.Count;

        await page.Click("Filters");
        await page.Click("Company");
        await page.Click(Companies.NameOf(3));

        Assert.Equal(0, shut);
        Assert.Equal(3, order.Company);
    }

    // What a save left old is read again by whoever opens the list.
    [Fact]
    public async Task A_list_opened_after_a_save_has_the_new_rows()
    {
        var companies = new Companies(20) { Table = typeof(ClosedPartsTests) };
        var order = new Freight();
        var page = Render(() => Ui.Field.Bind(() => order.Company)[Ui.FieldLabel["Company"], Ui.Combobox.Items(companies.Source())]);
        companies.Archived.Add(1);
        Rask.Core.Querying.QueryChanges.Saved([typeof(ClosedPartsTests)], Rask.Core.Querying.QueryChanges.Next(), Clock.Now);

        await page.Click("Company");

        page.Shows(Companies.NameOf(2));
        page.DoesNotShow(Companies.NameOf(1));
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

    // No button: a press on the field opens the list, by its id, by its label and by typing.
    [Theory]
    [InlineData("id")]
    [InlineData("label")]
    [InlineData("type")]
    public async Task A_combobox_of_several_answers_opens_by_its_field(string way)
    {
        var page = Render(() => Ui.Field.Bind(() => Marks)[Ui.Combobox.Items(["oak", "pine"])]);
        page.DoesNotShow("pine");

        await (way switch
        {
            "id" => page.On("input[role=\"combobox\"]").Click(),
            "label" => Press("Marks"),
            _ => page.Type("").Into("Marks"),
        });
        await page.On("[role=\"option\"]:has-text(\"pine\")").Click();

        Assert.Equal(["pine"], Marks);
        await page.On("[role=\"option\"]:has-text(\"oak\")").Click(); // open still, for the next
        Assert.Equal(["pine", "oak"], Marks);

        async Task Press(string label) => await page.Click(label);
    }

    [Fact]
    public async Task A_select_opens_by_its_label_and_by_its_words()
    {
        var page = Render(() => Ui.Field.Bind(() => Tab)[Ui.Select.Items(["one", "two"])]);

        await page.Click("Tab");
        await page.On("[role=\"option\"]:has-text(\"two\")").Click();

        Assert.Equal("two", Tab);
        Assert.False(page.Exists("[role=\"option\"]")); // one answer, and the list is shut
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
