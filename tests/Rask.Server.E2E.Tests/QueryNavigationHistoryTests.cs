using System.Text.RegularExpressions;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A move that changes only the query string takes the current history entry's place, as Livewire's
///     <c>#[Url]</c> does, so a live search leaves no Back stop at every pause; <c>.Pushing()</c> adds one. One
///     journey: a live search, a pushed page, then a change of path.
/// </summary>
/// <remarks>
///     <c>history.length</c> is what a reader's Back button walks, so it is what is counted. The WebAssembly host
///     makes the same move from the same navigator: <c>QueryNavigationHistoryWasmTests</c> in
///     <c>Rask.Site.E2E.Tests</c>.
/// </remarks>
public sealed class QueryNavigationHistoryTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Length = "() => history.length";

    [Fact]
    public async Task A_query_move_replaces_the_entry_unless_it_pushes_and_a_change_of_path_adds_one()
    {
        await using var session = await HookSession.OpenAsync<QueryHistoryPage>(playwright, journey: nameof(QueryNavigationHistoryTests));
        var page = session.Page;

        await session.StepAsync("a live search pause changes the address and adds no history entry", async () =>
        {
            var before = await page.EvaluateAsync<int>(Length);

            await page.FillAsync("#search", "ada");
            await Expect(page).ToHaveURLAsync(Ending(@"\?q=ada"));
            await page.FillAsync("#search", "adam");
            await Expect(page).ToHaveURLAsync(Ending(@"\?q=adam"));

            Assert.Equal(before, await page.EvaluateAsync<int>(Length));
        });

        await session.StepAsync("Pushing adds the entry and Back returns to the page before it", async () =>
        {
            var before = await page.EvaluateAsync<int>(Length);

            await page.ClickAsync("#next");
            await Expect(page.Locator("#page")).ToHaveTextAsync("page=2");
            var after = await page.EvaluateAsync<int>(Length);
            await page.GoBackAsync();

            Assert.Equal(before + 1, after);
            await Expect(page.Locator("#page")).ToHaveTextAsync("page=");
        });

        await session.StepAsync("a change of path still adds an entry", async () =>
        {
            // The step before went Back, so the pushed page is still a forward entry that this move takes the
            // place of: history.length cannot grow here. Back is what shows an entry was added.
            await page.ClickAsync("#other");
            await Expect(page.Locator("#where")).ToHaveTextAsync("path=/other");
            await page.GoBackAsync();

            await Expect(page.Locator("#where")).Not.ToHaveTextAsync("path=/other");
        });
    }

    private static Regex Ending(string pattern) => new(pattern + "$", RegexOptions.None, TimeSpan.FromSeconds(1));
}

internal sealed class Search
{
    public string Q { get; set; } = "";
}

/// <summary>A search field that moves the query as it is typed, a pager that pushes, and a link to another path.</summary>
public sealed partial class QueryHistoryPage(RouteState route) : Component
{
    private readonly Search _search = new();

    protected override Component? HeadAssets => Markup.Title["query history"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("where")[$"path={route.Path}"],
        P.Id("page")[$"page={route.Query["page"]}"],
        Input.Bind(() => _search.Q).Live().AfterBind(_ => { Go.With("q", _search.Q); }).Id("search"),
        Button.Id("next").OnClick(() => { Go.With("page", "2").Pushing(); })["next"],
        Button.Id("other").OnClick(() => { Go.To("/other"); })["other"]
    ];
}
