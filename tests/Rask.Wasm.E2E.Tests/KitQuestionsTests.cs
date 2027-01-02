using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>A published browser app drawn with <c>Rask.Ui</c> has the dialogs its questions are asked in, though it places none and the trimmer sees nobody name them.</summary>
public sealed class KitQuestionsTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_question_dialogs_are_in_the_page_with_their_words()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(KitQuestionsTests));

        await journey.StepAsync("a page with no form and no question", async () =>
        {
            await journey.Page.GotoAsync(host.BaseUrl + "/icon");
            await Expect(journey.Page.Locator("dialog#ui-confirm [data-rask-confirm-dialog=go]")).ToHaveTextAsync("Yes", new() { Timeout = 90_000 });
            await Expect(journey.Page.Locator("dialog#ui-confirm-leave [data-rask-leave=go]")).ToHaveTextAsync("Leave");
        });
    }
}
