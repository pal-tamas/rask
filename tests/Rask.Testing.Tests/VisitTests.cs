using Rask.Core.Routing;

namespace Rask.Testing.Tests;

[Route("/visit-tests/new")]
public sealed partial class VisitNewProduct : Component
{
    protected override Component? Render() =>
    [
        H1["New product"],
        Button.OnClick(() => Routes.VisitProductList().Go())["Save"],
        A.Href(Routes.VisitProductList())["Back to the list"]
    ];
}

[Route("/visit-tests/list")]
public sealed partial class VisitProductList : Component
{
    protected override Component? Render() => H1["All products"];
}

[Route("/visit-tests/old")]
public sealed partial class VisitMovedPage : Component
{
    // A page that sends the reader on as it mounts, as a live session lets it: the move is made once the walk is over.
    protected override async Task OnMount()
    {
        await Task.Yield();
        Routes.VisitProductList().Go();
    }

    protected override Component? Render() => H1["Moved"];
}

[Route("/visit-tests/search")]
public sealed partial class VisitSearchPage : Component
{
    [QueryParam] public string? Name { get; set; }

    [QueryParam] public int Page { get; set; } = 1;

    protected override Component? Render() =>
    [
        Input.Bind(() => Name).AriaLabel("Name"),
        Button.OnClick(() => Page++)["Next"],
        P[$"{Name} on page {Page}"]
    ];
}

/// <summary>A list whose pager is a component of its own, which writes the page's member. The list draws nothing else that follows the address.</summary>
[Route("/visit-tests/paged")]
public sealed partial class VisitPagedPage : Component
{
    [QueryParam] public int Page { get; set; } = 1;

    [QueryParam] public string? Name { get; set; }

    protected override Component? Render() =>
    [
        P[$"{Name ?? "All"} on page {Page}"],
        VisitPager.At(() => Page).Chosen(() => Name)
    ];
}

/// <summary>A list that counts how often it hears of an address, the first one too, and keeps its page within what there is: it writes the member there again.</summary>
[Route("/visit-tests/settling")]
public sealed partial class VisitSettlingPage : Component
{
    private int _heard;

    [QueryParam] public int Page { get; set; } = 1;

    [QueryParam] public string? Name { get; set; }

    protected override Task OnUpdated()
    {
        _heard++;
        Page = Math.Min(Page, 2);
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
    [
        P[$"{Name ?? "All"} on page {Page}, heard {_heard}"],
        Button.OnClick(() => Name = "Ash")["Only ash"],
        VisitPager.At(() => Page).Chosen(() => Name)
    ];
}

/// <summary>A list with a form of its own beside the pager: what is typed there is the page's, not the address's.</summary>
[Route("/visit-tests/noted")]
public sealed partial class VisitNotedPage : Component
{
    private readonly VisitNote _note = new();

    [QueryParam] public int Page { get; set; } = 1;

    [QueryParam] public string? Name { get; set; }

    protected override Component? Render() =>
    [
        P[$"Page {Page}, noted {_note.Text}"],
        Form.Model(_note).OnSubmit(_ => { })[Input.Bind(() => _note.Text).AriaLabel("Note")],
        VisitPager.At(() => Page).Chosen(() => Name)
    ];
}

public sealed class VisitNote
{
    public string Text { get; set; } = "";
}

/// <summary>What an app's own table does: it is handed the member and writes it.</summary>
public sealed partial class VisitPager : Component
{
    public required System.Linq.Expressions.Expression<Func<int>> At { get; set; }

    public required System.Linq.Expressions.Expression<Func<string?>> Chosen { get; set; }

    protected override Component? Render()
    {
        var (at, chosen) = (Rask.Core.Forms.ExpressionAccessor.Parse(At), Rask.Core.Forms.ExpressionAccessor.Parse(Chosen));
        return
        [
            Button.OnClick(() => at.Setter((int)at.Getter()! + 1))["Next"],
            Button.OnClick(() => at.Setter(1))["First"],
            Button.OnClick(() => chosen.Setter("Oak"))["Only oak"],
            Button.OnClick(() => chosen.Setter(null))["All of them"]
        ];
    }
}

// Rendered.Visit opens the app at a URL through the real router, so a test walks pages the way a person does.
public sealed class VisitTests
{
    [Fact]
    public void A_page_that_sends_the_reader_on_after_an_await_lands_them_there()
    {
        var page = Rendered.Visit("/visit-tests/old");

        page.Shows("All products");

        page.IsAt("/visit-tests/list");
    }

    [Fact]
    public async Task A_member_of_the_address_moves_it_from_a_handler_and_from_a_field()
    {
        var page = Rendered.Visit("/visit-tests/search?page=3");

        await page.Type("oak ").Into("Name");
        await page.Click("Next");

        page.Shows("oak on page 4");
        page.IsAt("/visit-tests/search?page=4&name=oak");
    }

    // The page's own code wrote nothing and none of its fields changed since the pager wrote them: the address did, and that draws it.
    [Fact]
    public async Task A_member_a_component_on_the_page_writes_moves_the_address_and_draws_the_page()
    {
        var page = Rendered.Visit("/visit-tests/paged");

        await page.Click("Next");
        page.Shows("All on page 2");
        page.IsAt("/visit-tests/paged?page=2");

        await page.Click("Next");
        page.Shows("All on page 3");

        await page.Click("Only oak");
        page.Shows("Oak on page 3");

        await page.Click("All of them");
        page.Shows("All on page 3");

        await page.Click("First");
        page.Shows("All on page 1");
        page.IsAt("/visit-tests/paged");
    }

    // As after a link: one move of the address is one OnUpdated, whoever wrote the member.
    [Fact]
    public async Task A_press_that_moves_the_address_is_heard_once_by_the_page()
    {
        var page = Rendered.Visit("/visit-tests/settling");

        await page.Click("Next");
        page.Shows("All on page 2, heard 2");

        await page.Click("Only ash");
        page.Shows("Ash on page 2, heard 3");
    }

    [Fact]
    public async Task A_page_that_writes_the_member_again_as_it_hears_of_it_settles()
    {
        var page = Rendered.Visit("/visit-tests/settling?page=2");

        await page.Click("Next");

        page.Shows("All on page 2, heard 2");
        await page.Click("Only oak");
        page.Shows("Oak on page 2, heard 3");
    }

    [Fact]
    public async Task What_is_typed_in_a_form_beside_the_list_stays_as_the_list_turns()
    {
        var page = Rendered.Visit("/visit-tests/noted");
        await page.Type("Call Ann").Into("Note");

        await page.Click("Next");

        page.Shows("Page 2, noted Call Ann");
        Assert.Equal("Call Ann", page.Find("input").Attribute("value"));
    }

    [Fact]
    public void Visiting_a_url_renders_the_page_registered_for_it()
    {
        var page = Rendered.Visit("/visit-tests/new");

        page.Shows("New product");

        page.IsAt("/visit-tests/new");
    }

    [Fact]
    public async Task A_click_that_navigates_moves_to_the_next_page()
    {
        var page = Rendered.Visit("/visit-tests/new");

        await page.Click("Save");

        page.Shows("All products");
        page.IsAt("/visit-tests/list");
    }

    [Fact]
    public async Task Following_a_link_moves_to_its_page()
    {
        var page = Rendered.Visit("/visit-tests/new");

        await page.Click("Back to the list");

        page.IsAt("/visit-tests/list");
    }

    [Fact]
    public void IsAt_fails_saying_where_the_page_is()
    {
        var page = Rendered.Visit("/visit-tests/new");

        var failure = Assert.Throws<PageException>(() => page.IsAt("/elsewhere"));

        Assert.Contains("but the page is at \"/visit-tests/new\"", failure.Message);
    }
}
