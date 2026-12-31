using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A toast's button runs a handler of the page that said it, from the outlet that draws it: the page shows what it changed, over the socket and over
///     plain requests. In WebAssembly: <c>ToastActionJourneyTests</c>.
/// </summary>
public sealed class ToastActionTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_toasts_button_redraws_the_page_that_said_it(bool overHttp)
    {
        await using var session = await HookSession.OpenAsync<ToastActionPage>(
            playwright, blockWebSockets: overHttp, journey: nameof(ToastActionTests) + (overHttp ? "-http" : ""));
        var page = session.Page;

        await session.StepAsync("a handler that is done at once", () => ToastActionJourneys.RedrawsThePageThatSaidItAsync(page));
        await session.StepAsync("one that awaits", () => ToastActionJourneys.ShowsWhatAnAwaitingHandlerChangesAsItGoesAsync(page));
        await session.StepAsync("one that holds no component", () => ToastActionJourneys.RedrawsForAHandlerThatHoldsNoComponentAsync(page));
        await session.StepAsync("one whose page is gone", () => ToastActionJourneys.RunsAfterThePageIsLeftAsync(page));
    }
}
