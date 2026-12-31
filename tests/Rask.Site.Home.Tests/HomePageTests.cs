namespace Rask.Site.Home;

/// <summary>The page before there is an app: what is published, what a crawler reads, what a reader is told.</summary>
public sealed partial class HomePageTests : ComponentTest
{
    [Fact]
    public async Task The_page_reads_whole_and_says_that_the_app_still_loads()
    {
        await using var db = await TestDatabase.Start();

        var page = Rendered.Render(() => HomePage);
        await page.Settled();

        Assert.Contains("Touch the app.", page.Find("main h1").TextContent, StringComparison.Ordinal);
        Assert.Contains("The app is loading.", page.Find(".saying").TextContent, StringComparison.Ordinal);
        Assert.NotNull(page.Find("[data-app]").Attribute("inert"));
        page.Shows("public partial class TodosPage");
    }

    [Theory]
    [InlineData("route model read rows form field submit list left row tick remove save rule todo title done create complete reopen gone")]
    public async Task Every_statement_that_does_something_can_be_pressed(string keys)
    {
        await using var db = await TestDatabase.Start();

        var page = Rendered.Render(() => HomePage);

        Assert.All(keys.Split(' '), key => Assert.Equal("button", page.Find($".ln[data-k=\"{key}\"]").Tag, ignoreCase: true));
    }
}
