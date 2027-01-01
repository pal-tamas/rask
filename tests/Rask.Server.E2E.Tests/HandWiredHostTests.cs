using System.Text.RegularExpressions;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     <c>builder.AddRask()</c> and <c>app.MapRask&lt;App&gt;()</c> give the same page <c>RaskApp</c> gives: its head, its toasts and the dialogs of both
///     questions. A root that writes some of it itself keeps its own, once. Over tests/Rask.Ui.Sample.
/// </summary>
public sealed partial class HandWiredHostTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_head_is_the_one_a_RaskApp_writes()
    {
        var hosted = await HeadAsync();

        var byHand = await HeadAsync("by-hand", "plain");

        Assert.Equal(hosted, byHand);
        Assert.Contains("data-rask-appearance", byHand, StringComparison.Ordinal);
        Assert.Contains("/css/app.css?v=", byHand, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("own-head", "charset=\"UTF-8\"", "/css/app.css?v=")]
    [InlineData("own-head-plain-link", "charset=\"utf-8\"", "href=\"/css/app.css\"")]
    public async Task A_root_that_writes_its_own_head_has_each_part_once_and_its_own(string root, string charset, string sheet)
    {
        var head = await HeadAsync("by-hand", root);

        Assert.Equal(
            (1, 1, 1, 1),
            (Regex.Count(head, "charset="), Regex.Count(head, "name=\"viewport\""), Regex.Count(head, "data-rask-appearance="), Regex.Count(head, "rel=\"stylesheet\"")));
        Assert.Contains(charset, head, StringComparison.Ordinal);
        Assert.Contains("content=\"width=device-width\"", head, StringComparison.Ordinal);
        Assert.Contains(sheet, head, StringComparison.Ordinal);
        Assert.Equal(root == "own-head", head.Contains("K='parcels.look'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("own-head")]
    public async Task Both_questions_are_asked_in_the_kits_dialogs_and_a_toast_is_shown_once(string root)
    {
        await using var app = await SampleApp.StartAsync("by-hand", root);
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(HandWiredHostTests) + "-" + root);
        var page = journey.Page;

        await journey.StepAsync("a press asks first", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/questions");
            await page.WaitForRask();
            await page.ClickAsync("#press");
            await Expect(page.Locator("dialog#ui-confirm")).ToBeVisibleAsync();
            await page.Locator("dialog#ui-confirm [data-rask-confirm-dialog=go]").ClickAsync();
            await Expect(page.Locator("#answer")).ToHaveTextAsync("pressed");
        });
        await journey.StepAsync("a toast stands once", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/questions/leave");
            await page.WaitForRask();
            await page.ClickAsync("#say");
            await Expect(page.GetByText("Said once")).ToHaveCountAsync(1);
        });
        await journey.StepAsync("a form with something typed asks before it is left", async () =>
        {
            await page.FillAsync("#text", "half a note");
            await page.ClickAsync("#away");
            await Expect(page.Locator("dialog#ui-confirm-leave")).ToBeVisibleAsync();
            await page.Locator("dialog#ui-confirm-leave [data-rask-leave=go]").ClickAsync();
            await Expect(page).ToHaveURLAsync(app.BaseUrl + "/");
        });
    }

    // What a host writes into the head. The manifest is a battery's of RaskApp (PWA), and no part of the document.
    private static async Task<string> HeadAsync(params string[] wiring)
    {
        await using var app = await SampleApp.StartAsync(wiring);
        using var client = new HttpClient();
        var html = await client.GetStringAsync(app.BaseUrl + "/", TestContext.Current.CancellationToken);
        return Tags().Matches(html[..html.IndexOf("</head>", StringComparison.Ordinal)]).Aggregate("", static (all, tag) => all + tag.Value + "\n");
    }

    [GeneratedRegex("<(meta|link(?=[^>]*stylesheet)|base|title)[^>]*>|<script[^>]*data-rask-appearance[^>]*>[^;]*;")]
    private static partial Regex Tags();
}
