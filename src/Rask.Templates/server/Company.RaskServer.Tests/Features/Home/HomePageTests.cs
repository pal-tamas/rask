using Company.RaskServer.Features.Home;

namespace Company.RaskServer.Tests.Features.Home;

// A page is tested through the test host: Page.Render mounts it as a live root, the way a visitor's browser would.
public sealed class HomePageTests
{
    [Fact]
    public void Home_page_greets_the_visitor()
    {
        var page = Page.Render(new HomePage());

        Assert.Contains("Hello, Rask!", page.Html);
    }
}
