using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A select, a radio group, a checkbox and a switch nobody listens to, on a live page (<c>OwnChoicesPage</c> in tests/Rask.Ui.Sample): what is chosen is the
///     browser's, holds while the page is drawn again, is what a form reads, and gives way when the page chooses another.
/// </summary>
public sealed class OwnChoicesTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Reads = """
        () => [...document.querySelectorAll('#choices input[name]')].filter(i => i.type === 'hidden' || i.checked).map(i => i.name + '=' + (i.type === 'checkbox' ? 'on' : i.value)).join('&')
        """;

    [Fact]
    public async Task What_is_chosen_holds_while_the_page_is_drawn_again_and_gives_way_to_the_pages_own_choice()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(OwnChoicesTests));
        var page = journey.Page;
        var select = page.GetByRole(AriaRole.Combobox, new() { Name = "Currency" });

        await journey.StepAsync("the defaults stand, and a form would read them", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/own-choices");
            await page.WaitForRask();
            await Expect(select).ToHaveTextAsync("Dollar");
            Assert.Equal("currency=usd&plan=a&news=on", await page.EvaluateAsync<string>(Reads));
        });

        await journey.StepAsync("each choice is drawn and read at once, and the page is sent nothing", async () =>
        {
            await select.ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Euro" }).ClickAsync();
            await page.GetByRole(AriaRole.Radio, new() { Name = "Large" }).ClickAsync();
            await page.GetByRole(AriaRole.Checkbox, new() { Name = "News" }).ClickAsync();
            await page.GetByRole(AriaRole.Switch, new() { Name = "Night" }).ClickAsync();

            await Expect(select).ToHaveTextAsync("Euro");
            Assert.Equal("currency=eur&plan=b&night=on", await page.EvaluateAsync<string>(Reads));
            Assert.Equal(0, await page.Locator("#choices [data-rask-on-click], #choices [data-rask-on-change], #choices [data-rask-on-input]").CountAsync());
        });

        await journey.StepAsync("drawn again, the page leaves them as the reader has them", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Draw again" }).ClickAsync();
            await Expect(page.Locator("output")).ToHaveTextAsync("1");
            await page.WaitForRask();

            await Expect(select).ToHaveTextAsync("Euro");
            Assert.Equal("currency=eur&plan=b&night=on", await page.EvaluateAsync<string>(Reads));
        });

        await journey.StepAsync("a row that can't be chosen isn't, and the keyboard chooses as the pointer does", async () =>
        {
            await select.ClickAsync();
            await Expect(page.GetByRole(AriaRole.Option, new() { Selected = true })).ToHaveTextAsync("Euro");
            await page.GetByRole(AriaRole.Option, new() { Name = "Forint" }).ClickAsync(new() { Force = true });
            await Expect(select).ToHaveTextAsync("Euro");
            await page.Keyboard.PressAsync("Escape");

            await select.FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await Expect(page.GetByRole(AriaRole.Listbox)).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("ArrowUp");
            await page.Keyboard.PressAsync("Enter");
            await Expect(select).ToHaveTextAsync("Dollar");
        });

        await journey.StepAsync("the page chooses another value: that one stands, and is what a form reads", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Pound for everyone" }).ClickAsync();
            await Expect(select).ToHaveTextAsync("Pound");
            await page.WaitForRask();
            await select.ClickAsync();
            await Expect(page.GetByRole(AriaRole.Option, new() { Selected = true })).ToHaveTextAsync("Pound");
            Assert.Contains("currency=gbp", await page.EvaluateAsync<string>(Reads), StringComparison.Ordinal);
        });
    }
}
