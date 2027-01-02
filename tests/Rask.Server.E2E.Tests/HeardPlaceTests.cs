using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     What a field shows after its text was sent, where the page around it has changed meanwhile: the value the page holds for the field at that place, and never what
///     another one sent.
/// </summary>
public sealed class HeardPlaceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Every message sent puts one more button with a handler before the box, with the very answer that empties it.
    [Fact]
    public async Task A_chat_box_is_empty_after_each_message_though_every_one_adds_a_button_above_it()
    {
        await using var session = await OpenAsync(keyedByPlace: false);
        var page = session.Page;
        await page.FillAsync("#name", "Ada");

        foreach (var said in (string[])["one", "two", "three"])
        {
            await session.StepAsync($"sent with Enter: {said}", async () =>
            {
                await page.FillAsync("#word", "correct-horse");
                await page.FillAsync("#words", said);
                await page.PressAsync("#words", "Enter");

                await Expect(page.Locator("#sent li span").Last).ToHaveTextAsync(said);
                await Expect(page.Locator("#words")).ToHaveValueAsync("");
                await Expect(page.Locator("#words")).ToBeFocusedAsync();
                await Expect(page.Locator("#word")).ToHaveValueAsync("");
            });
        }
    }

    [Fact]
    public async Task A_box_its_submit_empties_is_empty_though_a_message_before_it_went_away()
    {
        await using var session = await OpenAsync(keyedByPlace: false);
        var page = session.Page;
        await page.ClickAsync("#send");
        await Expect(page.Locator("#name-error")).ToBeVisibleAsync();

        await page.FillAsync("#name", "Ada");
        await page.FillAsync("#word", "correct-horse");
        await page.FillAsync("#words", "hello");
        await page.PressAsync("#words", "Enter");

        await Expect(page.Locator("#sent li")).ToHaveCountAsync(1);
        await Expect(page.Locator("#name-error")).ToHaveCountAsync(0);
        await Expect(page.Locator("#words")).ToHaveValueAsync("");
        await Expect(page.Locator("#word")).ToHaveValueAsync("");
    }

    public static TheoryData<bool, string> Changes => new()
    {
        { true, "insert" }, { true, "remove" }, { true, "move" }, { false, "insert" }, { false, "remove" }, { false, "move" },
    };

    // Typed in the last row and in the first, and pressed while the cursor still stands there: the text goes with the press.
    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Every_row_shows_its_own_text_once_rows_have_come_gone_or_moved(bool keyedByPlace, string change)
    {
        await using var session = await OpenAsync(keyedByPlace);
        var page = session.Page;
        await page.Locator(".line").Nth(2).FillAsync("third");
        await page.Locator(".line").Nth(0).FillAsync("first");

        await page.ClickAsync("#" + change);
        await ShowsWhatIsHeldAsync(page, change switch { "insert" => "new,first,B,third", "remove" => "B,third", _ => "third,first,B" });

        // And once more, now that every row has been heard.
        await page.Locator(".line").Nth(1).FillAsync("again");
        await page.ClickAsync("#" + change);
        await ShowsWhatIsHeldAsync(page, change switch { "insert" => "new,new,again,B,third", "remove" => "again", _ => "B,third,again" });
    }

    [Fact]
    public async Task What_is_typed_and_not_sent_yet_stays_in_its_row_when_another_comes_before_it()
    {
        await using var session = await OpenAsync(keyedByPlace: false);
        var page = session.Page;
        await page.Locator(".line").Nth(1).FillAsync("typing");

        HeardPlacePage.Bring();

        await Expect(page.Locator("#held")).ToHaveTextAsync("new,A,B,C");
        await Expect(page.Locator(".line").Nth(2)).ToHaveValueAsync("typing");
        await Expect(page.Locator(".line").Nth(1)).ToHaveValueAsync("A");
        await page.ClickAsync("#remove");
        await ShowsWhatIsHeldAsync(page, "A,typing,C");
    }

    private static async Task ShowsWhatIsHeldAsync(IPage page, string held)
    {
        await Expect(page.Locator("#held")).ToHaveTextAsync(held);
        await Expect(page.Locator(".line")).ToHaveCountAsync(held.Split(',').Length);
        foreach (var (i, text) in held.Split(',').Index())
        {
            await Expect(page.Locator(".line").Nth(i)).ToHaveValueAsync(text);
        }
    }

    private Task<HookSession> OpenAsync(bool keyedByPlace)
    {
        HeardPlacePage.KeyedByPlace = keyedByPlace;
        return HookSession.OpenAsync<HeardPlacePage>(playwright, journey: nameof(HeardPlaceTests));
    }
}
