using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     What a reader types into a form as it goes is never the next one's: another component, in the same place of the same page or on the
///     page a handler leads to, draws its field where the last one's stood, and neither shows nor hears what was typed there.
/// </summary>
/// <remarks>The browser half is <c>rask-anew.ts</c>.</remarks>
public sealed class NextComponentsFieldTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData("action", "step")]
    [InlineData("blur", "step")]
    [InlineData("pause", "step")]
    [InlineData("live", "step")]
    [InlineData("action", "page")]
    [InlineData("blur", "page")]
    [InlineData("pause", "page")]
    [InlineData("live", "page")]
    public async Task What_was_typed_as_a_form_went_is_not_the_next_forms(string mode, string to)
    {
        await using var session = await HookSession.OpenAsync<NextFormApp>(
            playwright, path: $"/next/first?mode={mode}&to={to}", journey: $"{nameof(NextComponentsFieldTests)}-{mode}-{to}");
        var page = session.Page;

        await session.StepAsync("typed while the handler that leads on is still at work", async () =>
        {
            await page.Locator("#search").PressSequentiallyAsync("kept");
            await page.ClickAsync("#next");
            await page.Locator("#field").PressSequentiallyAsync("of the first");
            await Expect(page.Locator("#form")).ToHaveTextAsync("second");
        });

        await session.StepAsync("the next form's field is as its own form has it", async () =>
        {
            await Expect(page.Locator("#field")).ToHaveValueAsync("its own");
            await page.WaitForTimeoutAsync(900); // past the pause a field counts
            await page.ClickAsync("#say");

            await Expect(page.Locator("#said")).ToHaveTextAsync("its own, 0 heard");
            await Expect(page.Locator("#field")).ToHaveValueAsync("its own");
        });

        await session.StepAsync("what the layout keeps is still the reader's", async () =>
        {
            await Expect(page.Locator("#search")).ToHaveValueAsync("kept");
            Assert.Empty(session.PageErrors);
        });
    }

    [Fact]
    public async Task What_is_being_typed_stays_when_its_own_form_draws_something_ahead_of_it()
    {
        await using var session = await HookSession.OpenAsync<NextFormApp>(
            playwright, path: "/next/first?mode=action&to=ahead", journey: nameof(NextComponentsFieldTests) + "-ahead");
        var page = session.Page;

        await page.ClickAsync("#next");
        await page.Locator("#field").PressSequentiallyAsync("still mine");
        await Expect(page.Locator("#ahead")).ToBeVisibleAsync();

        await Expect(page.Locator("#field")).ToHaveValueAsync("still mine");
        await Expect(page.Locator("#field")).ToBeFocusedAsync();
        await page.ClickAsync("#say");
        await Expect(page.Locator("#said")).ToHaveTextAsync("still mine, 1 heard");
    }
}

public sealed partial class NextFormApp : Component
{
    protected override Component? HeadAssets => Markup.Title["Next"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

/// <summary>What stands over both pages, and is one component on both.</summary>
[Route("/next")]
public sealed partial class NextFormLayout : Component
{
    private string? Search { get; set; }

    protected override Component? Render() => Div[Input.Bind(() => Search).Id("search").AriaLabel("Search"), Main[Outlet]];
}

[Route("first")]
[ParentRoute(typeof(NextFormLayout))]
public sealed partial class NextFirstPage : Component
{
    [QueryParam] public string Mode { get; set; } = "";

    [QueryParam] public string To { get; set; } = "";

    private bool _second;

    protected override Component? Render() => _second
        ? NextSecondForm.Mode(Mode)
        : NextFirstForm.Mode(Mode).To(To).OnNext(() => _second = true);
}

[Route("second")]
[ParentRoute(typeof(NextFormLayout))]
public sealed partial class NextSecondPage : Component
{
    [QueryParam] public string Mode { get; set; } = "";

    protected override Component? Render() => NextSecondForm.Mode(Mode);
}

public sealed partial class NextFirstForm : Component
{
    public string Mode { get; set; } = "";

    public string To { get; set; } = "";

    public Callback OnNext { get; set; }

    private string? Name { get; set; }

    private int _heard;
    private bool _ahead;
    private string _said = "";

    protected override Component? Render() => Div[
        _ahead ? Button.Id("ahead").OnClick(() => _said = "")["Ahead"] : null,
        NextField.Of(() => Name, Mode, () => _heard++),
        P.Id("form")["first"],
        Button.Id("next").OnClick(Next)["Next"],
        Button.Id("say").OnClick(() => _said = $"{Name}, {_heard} heard")["Say"],
        P.Id("said")[_said]
    ];

    private async Task Next()
    {
        await Task.Delay(1500);
        switch (To)
        {
            case "page":
                Routes.NextSecondPage(Mode: Mode).Go();
                break;
            case "ahead":
                _ahead = true;
                break;
            default:
                await OnNext.Invoke();
                break;
        }
    }
}

public sealed partial class NextSecondForm : Component
{
    public string Mode { get; set; } = "";

    private string? Name { get; set; } = "its own";

    private int _heard;
    private string _said = "";

    protected override Component? Render() => Div[
        NextField.Of(() => Name, Mode, () => _heard++),
        P.Id("form")["second"],
        Button.Id("say").OnClick(() => _said = $"{Name}, {_heard} heard")["Say"],
        P.Id("said")[_said]
    ];
}

/// <summary>The one field both forms draw, in each way a field tells its page.</summary>
internal static class NextField
{
    internal static Component Of(System.Linq.Expressions.Expression<Func<string?>> name, string mode, Action heard)
    {
        var field = Markup.Input.Bind(name).Id("field").AriaLabel("Name").AfterBind(_ => heard());
        return mode switch
        {
            "blur" => field.Blur(),
            "pause" => field.Debounce(700.Milliseconds),
            "live" => field.Live(),
            _ => field,
        };
    }
}
