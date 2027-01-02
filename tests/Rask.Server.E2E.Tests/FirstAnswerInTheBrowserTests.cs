using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Querying;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>A page over a slow query is in the tab after about a second, and its rows and its form come into it where they stand.</summary>
/// <remarks>What the server answers, to a browser and to what is none, is FirstAnswerTests of Rask.Server.Tests.</remarks>
public sealed class FirstAnswerInTheBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_slow_query_keeps_no_reader_before_an_empty_tab()
    {
        var crates = new SlowCrates();
        // Opened while nothing is read, which a page answered only once it is read could not be.
        await using var session = await HookSession.OpenAsync<SlowCratesApp>(
            playwright, path: "/slow-crates", services: services => services.AddSingleton(crates), journey: nameof(FirstAnswerInTheBrowserTests));
        var page = session.Page;
        await Expect(page.Locator("#reading")).ToBeVisibleAsync();
        await Expect(page.Locator("#name")).ToHaveCountAsync(0);
        await page.EvaluateAsync("() => { window.__same = true; }");

        crates.Read.SetResult("Crate 7");

        await Expect(page.Locator("#name")).ToHaveValueAsync("Crate 7");
        await Expect(page.Locator("#reading")).ToHaveCountAsync(0);
        await page.FillAsync("#name", "Crate 8");
        await page.ClickAsync("#save");
        await Expect(page.Locator("#saved")).ToHaveTextAsync("Crate 8");
        Assert.True(await page.EvaluateAsync<bool>("() => window.__same === true"));
        Assert.Empty(session.PageErrors);
    }
}

/// <summary>What the page reads, for as long as the test says.</summary>
public sealed class SlowCrates
{
    public TaskCompletionSource<string> Read { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed partial class SlowCratesApp : Component
{
    protected override Component? HeadAssets => Markup.Title["Crates"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

[Route("/slow-crates")]
public sealed partial class SlowCratesPage(SlowCrates crates) : Component
{
    private string _saved = "";

    public sealed class Crate
    {
        public string Name { get; set; } = "";
    }

    private Query<Crate> Model => Query(async () => new Crate { Name = await crates.Read.Task });

    protected override Component? Render() =>
    [
        H1["Crates"],
        Model.Data is { } crate
            ? Form.Model(crate).OnSubmit(c => _saved = c.Name)[Input.Bind(() => crate.Name).Id("name").AriaLabel("Name"), Button.Type(ButtonType.Submit).Id("save")["Save"]]
            : P.Id("reading")["…"],
        P.Id("saved")[_saved]
    ];
}
