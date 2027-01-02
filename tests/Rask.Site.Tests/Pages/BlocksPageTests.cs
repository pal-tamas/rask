using Rask.Core.Routing;
using Rask.Site.Kit;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Pages;

/// <summary>shadcn's blocks: each on the page of its kind and alone in a frame, with the files an app copies, which are the ones that draw it.</summary>
public sealed class BlocksPageTests
{
    // The files stand in tabs, all but one closed: the markup is looked at, and not what a reader sees first.
    private static Rendered<global::Rask.Site.App> At(RouteUrl address)
    {
        var page = Rendered.Render(new global::Rask.Site.App(), TestServices.Default(routeState: new RouteState { Path = address }));
        page.SeeClosed();
        return page;
    }

    public static TheoryData<string> Names() => new(KitBlocks.All.Select(static block => block.Name));

    [Theory]
    [MemberData(nameof(Names))]
    public void A_block_is_drawn_alone_and_on_the_page_of_its_kind_with_every_file_of_it(string name)
    {
        var block = KitBlocks.All.Single(one => one.Name == name);
        var alone = At(global::Rask.Site.Routes.BlockPage(name));
        var among = At(global::Rask.Site.Routes.BlocksOfKindPage(block.Kind));

        Assert.NotEmpty(alone.FindAll("[data-kit] [data-slot]"));
        Assert.Equal($"/blocks/view/{name}/", among.Find($"#{name} iframe").Attribute("src"));
        Assert.Equal(block.Files.Select(static file => file.Code.ReplaceLineEndings("\n")), among.FindAll($"#{name} pre code").Select(static code => code.TextContent.ReplaceLineEndings("\n").TrimEnd('\n')));
        Assert.All(block.Files, static file => Assert.Matches($@"\bsealed (partial class|record) {Path.GetFileNameWithoutExtension(file.Name)}\b", file.Code));
    }

    [Fact]
    public void The_pages_of_blocks_wait_for_no_app_and_name_every_kind()
    {
        var page = At(global::Rask.Site.Routes.BlocksPage());

        Assert.DoesNotContain("data-rask-on-", page.Html, StringComparison.Ordinal);
        Assert.Equal(["/blocks/", .. BlocksView.Kinds.Select(static kind => $"/blocks/{kind}/")], page.FindAll("nav[aria-label=\"Blocks\"] a").Select(static way => way.Attribute("href")));
        Assert.Equal("page", page.FindAll("nav[aria-label=\"Blocks\"] a")[0].Attribute("aria-current"));
        Assert.NotEmpty(page.FindAll("iframe"));
    }
}
