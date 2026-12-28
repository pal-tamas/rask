using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form of rows in a real browser: a row added and deleted again refuses no save, and a refusal about a row the page does
///     not show is on the screen all the same.
/// </summary>
/// <remarks>
///     TA, 2026-12-28: a permit added to a driver and deleted again kept its rule, and no save went through, with nothing to read.
///     One journey over one page; which rules are asked is RemovedRowTests' of Rask.Core.Tests.
/// </remarks>
public sealed class RemovedRowTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_deleted_row_refuses_no_save_and_a_row_out_of_sight_says_why_it_does()
    {
        await using var session = await HookSession.OpenAsync<RemovedRowPage>(playwright, journey: nameof(RemovedRowTests));
        var page = session.Page;
        var said = page.Locator("#said");
        var alert = page.Locator("[data-rask-form-refused]");

        await session.StepAsync("a row added and deleted again is saved past", async () =>
        {
            await page.ClickAsync("#add");
            await Expect(page.Locator("input.permit")).ToHaveCountAsync(1);
            await page.ClickAsync("[data-remove]");
            await Expect(page.Locator("input.permit")).ToHaveCountAsync(0);

            await page.ClickAsync("#save");

            await Expect(said).ToHaveTextAsync("saved 1");
            await Expect(alert).ToHaveCountAsync(0);
        });
        await session.StepAsync("a row in a closed section is shown, and takes the reader's focus", async () =>
        {
            await page.ClickAsync("#add");
            await Expect(page.Locator("input.permit")).ToHaveCountAsync(1);
            await page.ClickAsync("summary");
            await Expect(page.Locator("input.permit")).ToBeHiddenAsync();

            await page.ClickAsync("#save");

            await Expect(page.Locator("input.permit")).ToBeFocusedAsync();
            await Expect(page.GetByText("This field is required.")).ToBeVisibleAsync();
            await Expect(alert).ToHaveCountAsync(0);
        });
        await session.StepAsync("a row the page does not draw is said by the form, on the screen", async () =>
        {
            await page.ClickAsync("#hide");
            await Expect(page.Locator("input.permit")).ToHaveCountAsync(0);

            await page.ClickAsync("#save");

            await Expect(alert).ToBeInViewportAsync();
            await Expect(alert).ToContainTextAsync("Permit name: This field is required.");
            await Expect(said).ToHaveTextAsync("saved 1");
        });
        Assert.Empty(session.PageErrors);
    }
}

/// <summary>A driver's permits: rows added, deleted, folded away in a section and left out by the page.</summary>
public sealed partial class RemovedRowPage : Component
{
    private readonly Driver _driver = new();
    private bool _hidden;
    private int _saves;

    protected override Component? HeadAssets => Markup.Title["removed rows"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Main[
        P.Id("said")[$"saved {_saves}"],
        Form.Model(_driver).OnSubmit(_ => { _saves++; })[
            Button.Id("add").Type(ButtonType.Button).OnClick(() => _driver.Permits.Add(new()))["Add a permit"],
            Button.Id("hide").Type(ButtonType.Button).OnClick(() => { _hidden = true; })["Hide the permits"],
            Button.Id("save").Type(ButtonType.Submit)["Save"],
            _hidden
                ? null
                : Details.Open(true)[
                    Summary["Permits"],
                    _driver.Permits.Select(permit => Div.Key(permit.Id)[
                        Ui.Input.Bind(() => permit.PermitName).Validate(Rules.Given).Label("Name").InputClass("permit"),
                        Button.Type(ButtonType.Button).Data(("remove", "")).OnClick(() => _driver.Permits.Remove(permit))["Delete"]
                    ])
                ],
            // Past the fold, so what the form says at its end has to be brought into view.
            Div.Style("height:200vh")["…"]
        ]
    ];

    private sealed class Driver
    {
        public List<Permit> Permits { get; } = [];
    }

    private sealed class Permit
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string? PermitName { get; set; }
    }
}
