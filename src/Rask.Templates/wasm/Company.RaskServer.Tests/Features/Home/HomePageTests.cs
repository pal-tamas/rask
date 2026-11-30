namespace Company.RaskServer.Tests.Features.Home;

// The project's generated Markup class puts the app's pages in reach by name, as they are in markup. This project
// compiles the app's sources and shares its root namespace, so it is the app's. It is imported below the namespace
// line: up top, C# would find the page's type first.
using static Company.RaskServer.Markup;

public sealed class HomePageTests
{
    [Fact]
    public void Home_page_greets_the_visitor()
    {
        var page = Page.Render(() => HomePage);

        Assert.Contains("Hello, Rask!", page.Html);
    }
}
