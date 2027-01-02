using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>A deleted row hands its focus to the one beside it in the browser host too: the same page and walk as the server's <c>DeletedRowTests</c>.</summary>
public sealed class DeletedRowJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_deleted_row_hands_its_focus_to_the_one_beside_it()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(DeletedRowJourneyTests));

        await DeletedRowJourneys.AllAsync(journey.Page, journey.StepAsync, async () =>
        {
            await journey.Page.GotoAsync("about:blank");
            await journey.Page.GotoAsync(host.BaseUrl + "/deleted-row");
            await Expect(journey.Page.Locator("#edited")).ToHaveTextAsync("edited 0", new() { Timeout = 90_000 });
        });
    }
}
