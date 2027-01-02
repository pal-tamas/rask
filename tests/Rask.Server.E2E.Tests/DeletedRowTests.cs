using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A deleted row hands its focus to the same control of the next row, else of the one before, else to the list: over the socket and over plain
///     requests. The runtime half is <c>rask-row-focus.ts</c>. In WebAssembly: <c>DeletedRowJourneyTests</c>.
/// </summary>
public sealed class DeletedRowTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deleted_row_hands_its_focus_to_the_one_beside_it(bool overHttp)
    {
        await using var session = await HookSession.OpenAsync<DeletedRowPage>(
            playwright, blockWebSockets: overHttp, services: KitQuestions.Drawn, journey: nameof(DeletedRowTests) + (overHttp ? "-http" : ""));

        await DeletedRowJourneys.AllAsync(session.Page, session.StepAsync, async () =>
        {
            await session.LoadAgainAsync();
            await session.HooksLoadedAsync();
        });
    }
}
