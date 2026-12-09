namespace Company.RaskServer.Tests.Features.Home;

// A test that renders markup derives from ComponentTest and is partial, as a component is: the app's pages are in
// reach by name, as they are in markup, and Render shows one.
public sealed partial class HomePageTests : ComponentTest
{
    [Fact]
    public void Home_page_greets_the_visitor()
    {
        var page = Render(HomePage);

        Assert.Contains("Hello, Rask!", page.Html);
    }
}
