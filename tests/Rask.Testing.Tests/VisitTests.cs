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
