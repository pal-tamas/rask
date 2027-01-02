using Rask.Core.Routing;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Pages;

/// <summary>The home page: shadcn's frame and cards, drawn with the kit, and a whole app as its two files, readable and to be followed as it is published.</summary>
public sealed class HomePageTests
{
    private static Rendered<global::Rask.Site.App> Page() =>
        Rendered.Render(new global::Rask.Site.App(), TestServices.Default(routeState: new RouteState { Path = global::Rask.Site.Routes.HomePage() }));

    [Fact]
    public void Both_files_stand_on_the_page_and_nothing_of_the_app_runs_there()
    {
        var page = Page();

        Assert.Equal("The whole app, in C#", page.Find("main h1").TextContent);
        Assert.Contains("A whole app.", string.Concat(page.FindAll("main h2").Select(static h => h.TextContent)), StringComparison.Ordinal);
        Assert.Contains("public partial class TodosPage", page.Find("#file-page .code").TextContent, StringComparison.Ordinal);
        Assert.Contains("public partial class Todo", page.Find("#file-todo .code").TextContent, StringComparison.Ordinal);
        Assert.Empty(Asking(page));
    }

    // What would wait for the app. A sidebar's own field is none: it says how the sidebar stands, and nothing in these cards turns one.
    private static List<string> Asking(Rendered page) =>
        [.. System.Text.RegularExpressions.Regex.Matches(page.Html, "<[^>]* data-rask-on-[^>]*>").Select(static tag => tag.Value).Where(static tag => !tag.Contains("data-sidebar=\"state\"", StringComparison.Ordinal))];

    /// <summary>The cards are the generator's (Rask.Site.Kit/Generated/Cards.g.cs), and so is the code the page beside them shows.</summary>
    [Fact]
    public void Every_card_leads_to_itself_over_the_code_that_draws_it()
    {
        var page = Page();
        var codes = Rendered.Render(new global::Rask.Site.App(), TestServices.Default(routeState: new RouteState { Path = global::Rask.Site.Routes.CardsPage() }));

        var links = page.FindAll("main a[href^=\"/ui/cards/#\"]").Select(static link => link.Attribute("href")!.Split('#')[1]).ToList();
        var shown = codes.FindAll("main > [id]").Select(static card => card.Id!).ToList();

        Assert.Equal(16, links.Count);
        Assert.Equal(links.Order(StringComparer.Ordinal), shown.Order(StringComparer.Ordinal));
        Assert.All(shown, card =>
        {
            Assert.NotEmpty(codes.FindAll($"#{card} [data-slot=\"card\"]"));
            Assert.Contains("Ui.Card", codes.Find($"#{card} pre").TextContent, StringComparison.Ordinal);
        });
        Assert.Empty(Asking(codes));
    }

    /// <summary>What a reader follows is a link to a place on the page: it needs no script, and the keyboard reaches it.</summary>
    [Fact]
    public async Task Every_step_is_a_link_to_a_line_that_is_there()
    {
        var page = Page();

        // One flow is open at a time, and the page opens with the first.
        var steps = Steps();
        foreach (var flow in page.FindAll(".steps summary").Skip(1).Select(heading => heading.TextContent).ToList())
        {
            await page.Click(flow);
            steps.AddRange(Steps());
        }

        var places = page.FindAll("a.ln").Select(line => "#" + line.Id).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(16, steps.Count);
        Assert.All(steps, step => Assert.Contains(step, places));

        List<string> Steps() => [.. page.FindAll("a.step").Select(step => step.Attribute("href")!)];
    }

    [Theory]
    [InlineData("authentication")]
    [InlineData("jobs")]
    [InlineData("mail")]
    [InlineData("file-storage")]
    [InlineData("outbox")]
    [InlineData("localization")]
    [InlineData("testing")]
    [InlineData("deployment")]
    public void What_else_is_in_the_box_leads_to_its_guide(string guide)
    {
        var page = Page();

        var link = page.Find($"main a[href=\"/docs/{guide}/\"]");

        Assert.NotNull(global::Rask.Site.Features.GuideCatalog.ReadMarkdown(guide));
        Assert.NotEmpty(link.TextContent);
    }
}
