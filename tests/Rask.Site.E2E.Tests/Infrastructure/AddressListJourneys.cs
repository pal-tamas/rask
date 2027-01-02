using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests.Infrastructure;

/// <summary>What a reader does with a list whose filters are members of its address, on the page <c>AddressListPage</c> of either host.</summary>
public static class AddressListJourneys
{
    private const string Length = "() => history.length";

    /// <summary>A search with a blank in it, typed with a pause at each place a blank could be lost: the field keeps it and the address cuts it.</summary>
    public static async Task SearchesAsync(IPage page)
    {
        await page.Locator("#next").ClickAsync();
        await Expect(page).ToHaveURLAsync(Ending(@"\?page=2"));
        var before = await page.EvaluateAsync<int>(Length);
        var reads = await ReadsAsync(page);

        await page.Locator("#search").FocusAsync();
        await page.Keyboard.TypeAsync("red");
        await Expect(page).ToHaveURLAsync(Ending(@"\?search=red")); // and the list is at its first page again
        await page.Keyboard.TypeAsync(" ");
        await page.WaitForTimeoutAsync(400); // twice the pause a field counts: the blank has been sent
        await Expect(page.Locator("#search")).ToHaveValueAsync("red ");
        await page.Keyboard.TypeAsync("oak");
        await Expect(page).ToHaveURLAsync(Ending(@"\?search=red(%20|\+)oak"));

        await Expect(page.Locator("#rows")).ToHaveTextAsync("red oak Small 2, red oak Small 4, red oak Large 6");
        await Expect(page.Locator("#search")).ToHaveValueAsync("red oak");
        Assert.Equal(before, await page.EvaluateAsync<int>(Length));
        Assert.Equal(reads + 2, await ReadsAsync(page)); // one a move, and the blank moved nothing
    }

    /// <summary>A size chosen speaks at once, and a page turned in code follows.</summary>
    public static async Task ChoosesAsync(IPage page)
    {
        await page.Locator("#size").SelectOptionAsync("Large");
        await Expect(page).ToHaveURLAsync(Ending(@"\?search=red(%20|\+)oak&size=large"));
        await Expect(page.Locator("#rows")).ToHaveTextAsync("red oak Large 6, red oak Large 8, red oak Large 10");

        await page.Locator("#next").ClickAsync();

        await Expect(page).ToHaveURLAsync(Ending("&size=large&page=2"));
        await Expect(page.Locator("#rows")).ToHaveTextAsync("red oak Large 12");
    }

    /// <summary>A link leaves a stop: Back returns to the address the members had, and they to it.</summary>
    public static async Task GoesBackAsync(IPage page)
    {
        await page.Locator("#red").ClickAsync();
        await Expect(page.Locator("#shown")).ToHaveTextAsync("red|Any|2");
        await Expect(page.Locator("#search")).ToHaveValueAsync("red");

        await page.GoBackAsync();

        await Expect(page.Locator("#shown")).ToHaveTextAsync("red oak|Large|2");
        await Expect(page.Locator("#search")).ToHaveValueAsync("red oak");
        await Expect(page.Locator("#size")).ToHaveValueAsync("Large");
    }

    /// <summary>A form with a submit of its own keeps what is filled in, whatever else moves, and the submit moves all of it.</summary>
    public static async Task SubmitsAsync(IPage page)
    {
        await page.Locator("#wood").FillAsync("ash");
        await page.Locator("#dry").CheckAsync();
        await page.Locator("#size").SelectOptionAsync("Small");
        await Expect(page).ToHaveURLAsync(Ending(@"\?search=red(%20|\+)oak&size=small"));
        await Expect(page.Locator("#wood")).ToHaveValueAsync("ash");
        var before = await page.EvaluateAsync<int>(Length);

        await page.Locator("#apply").ClickAsync();

        await Expect(page).ToHaveURLAsync(Ending("&size=small&wood=ash&dry=true"));
        await Expect(page.Locator("#filtered")).ToHaveTextAsync("ash|True");
        Assert.Equal(before, await page.EvaluateAsync<int>(Length));
    }

    /// <summary>The answer to the address before arrives last: the rows of the address now stay.</summary>
    public static async Task KeepsTheNewerAnswerAsync(IPage page)
    {
        await page.Locator("#size").SelectOptionAsync("Any");
        await page.Locator("#search").FillAsync("held");
        await Expect(page).ToHaveURLAsync(new Regex(@"\?search=held&", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await page.Locator("#search").FillAsync("pine");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("red pine Small 1, red pine Small 3, red pine Large 5");

        await page.Locator("#release").ClickAsync();
        await page.Locator("#next").ClickAsync();

        await Expect(page.Locator("#rows")).ToHaveTextAsync("red pine Large 7, red pine Large 9, red pine Large 11");
    }

    /// <summary>A form with something unsaved asks before the reader leaves the page, and a filter does not leave it.</summary>
    public static async Task DoesNotAskAsync(IPage page)
    {
        var asked = 0;
        page.Dialog += async (_, dialog) =>
        {
            asked++;
            await dialog.AcceptAsync();
        };
        await page.Locator("#note").FillAsync("half a thought");

        await page.Locator("#size").SelectOptionAsync("Large");
        await Expect(page).ToHaveURLAsync(new Regex("size=large", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await page.Locator("#search").FillAsync("oak");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("red oak Large 6, red oak Large 8, red oak Large 10");

        await Expect(page.Locator("#note")).ToHaveValueAsync("half a thought");
        Assert.Equal(0, asked);
    }

    private static async Task<int> ReadsAsync(IPage page) => int.Parse(await page.Locator("#reads").InnerTextAsync(), CultureInfo.InvariantCulture);

    private static Regex Ending(string pattern) => new(pattern + "$", RegexOptions.None, TimeSpan.FromSeconds(1));
}
