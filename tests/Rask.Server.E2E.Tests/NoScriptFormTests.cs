using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>A form in a browser that runs no script: filled, refused, corrected and saved, by the browser alone.</summary>
public sealed class NoScriptFormTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private readonly NoScriptOrders _orders = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_same_form_saves_the_same_with_script_and_without(bool script)
    {
        await using var session = await OpenAsync(script);
        // Where the runtime runs, a form has its own fields and no other.
        await Expect(session.Page.Locator("input[name=__rask]")).ToHaveCountAsync(script ? 0 : 1);

        await FillAsync(session.Page, "Lamp");
        await session.Page.ClickAsync("#save");
        await Expect(session.Page.Locator("#count")).ToHaveTextAsync("1");

        Assert.Equal(["Lamp|12|1234.5|Large|one\ntwo|correct-horse"], _orders.Saved);
        Assert.DoesNotContain("correct-horse", session.Page.Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refused_it_says_why_keeps_what_was_typed_and_is_saved_once_corrected()
    {
        await using var session = await OpenAsync(script: false);
        await FillAsync(session.Page, "");
        await session.Page.ClickAsync("#save");

        await Expect(session.Page.GetByText("A name is needed.")).ToBeVisibleAsync();
        await Expect(session.Page.Locator("#pieces")).ToHaveValueAsync("12");
        await Expect(session.Page.Locator("#password")).ToHaveValueAsync("");
        Assert.Empty(_orders.Saved);

        await session.Page.FillAsync("#name", "Chair");
        await session.Page.ClickAsync("#save");
        await Expect(session.Page.Locator("#count")).ToHaveTextAsync("1");
        await session.Page.ReloadAsync(); // asks for the page, and sends nothing again
        Assert.StartsWith("Chair|12|", Assert.Single(_orders.Saved), StringComparison.Ordinal);
    }

    // The browser drops the first answer and shows the second.
    [Theory]
    [InlineData("")] // a rule says no
    [InlineData("refused")] // the handler throws
    [InlineData("Lamp")]
    public async Task Pressed_twice_in_one_click_it_says_the_same_and_saves_once(string name)
    {
        await using var session = await OpenAsync(script: false);
        await FillAsync(session.Page, name);
        await session.Page.DblClickAsync("#save");

        if (name is "Lamp")
        {
            await Expect(session.Page.Locator("#count")).ToHaveTextAsync("1");
            await Expect(session.Page.Locator("[role=alert]")).ToHaveCountAsync(0);
            Assert.Single(_orders.Saved);
            return;
        }

        await Expect(session.Page.GetByText(name.Length == 0 ? "A name is needed." : "The save failed.").First).ToBeVisibleAsync();
        await Expect(session.Page.Locator("#pieces")).ToHaveValueAsync("12");
        Assert.Empty(_orders.Saved);
    }

    // The kit's toast is opened by a script: what it would say stands at the top of the page.
    [Fact]
    public async Task What_a_toast_would_say_can_be_read()
    {
        await using var session = await OpenAsync(script: false);
        await FillAsync(session.Page, "refused");
        await session.Page.ClickAsync("#save");

        var said = session.Page.Locator("main > [role=alert]").First;
        await Expect(said).ToBeVisibleAsync();
        await Expect(said).ToBeFocusedAsync();
        await Expect(session.Page.Locator("#name")).ToHaveValueAsync("refused");
    }

    // Each in the kind its toast had: an error in red and read out at once, anything else as the page's own text.
    [Fact]
    public async Task An_error_is_told_apart_from_what_went_well()
    {
        await using var session = await OpenAsync(script: false);
        await FillAsync(session.Page, "half");
        await session.Page.ClickAsync("#save");

        var (wrong, well) = (session.Page.Locator("main > [role=alert]"), session.Page.Locator("main > [role=status]"));
        await Expect(wrong).ToHaveTextAsync("The warehouse doesn't answer.");
        await Expect(well).ToHaveTextAsync("The price is kept.");
        await Expect(wrong).ToHaveCSSAsync("color", "rgb(225, 45, 45)"); // without the kit's sheet
        await Expect(wrong).ToHaveCSSAsync("border-top-color", "rgb(225, 45, 45)");
        await Expect(well).ToHaveCSSAsync("color", "rgb(0, 0, 0)");
    }

    // Without the script an amount arrives as it was typed: it is read as one that was pasted, whole or not at all, and never as another number.
    [Theory]
    [InlineData("1234.5")]
    [InlineData("1,234.50")]
    [InlineData("12,34")]
    [InlineData("1.234,50")]
    [InlineData("1 234.5")]
    [InlineData("12 pcs")]
    public async Task An_amount_is_read_as_the_same_number_both_ways_or_by_neither(string typed)
    {
        List<string> both = [];
        foreach (var script in (bool[])[true, false])
        {
            await using var session = await OpenAsync(script);
            await session.Page.FillAsync("#name", "Lamp");
            await session.Page.FillAsync("#price", typed);
            await session.Page.ClickAsync("#save");
            await Expect(session.Page.Locator("#count:text-is('1'), #price[aria-invalid=true]")).ToHaveCountAsync(1);
            both.Add(_orders.Saved.Count == 0 ? "refused" : _orders.Saved[0]);
            _orders.Saved.Clear();
        }

        Assert.Equal(both[0], both[1]);
    }

    private static async Task FillAsync(IPage page, string name)
    {
        await page.FillAsync("#name", name);
        await page.FillAsync("#pieces", "12");
        await page.FillAsync("#price", "1,234.50");
        await page.SelectOptionAsync("#size", "Large");
        await page.FillAsync("#notes", "one\ntwo");
        await page.FillAsync("#password", "correct-horse");
    }

    private Task<HookSession> OpenAsync(bool script) =>
        HookSession.OpenAsync<NoScriptFormPage>(
            playwright, new() { JavaScriptEnabled = script, Locale = "en-US" }, journey: nameof(NoScriptFormTests), path: "/no-script-form",
            services: all => all.AddSingleton(_orders));
}
