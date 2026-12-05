using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Cqrs;
using Rask.Jobs;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     <c>Ui.WorkNotices</c> and <c>Ui.WorkList</c> on a Server page (#1293), at a desktop's width and a phone's: as the job
///     reports, its row is read again and the bar moves with it on the page; when the job ends the list says so and a screen reader hears it, and
///     once the flyout has been opened the bell's count is gone.
/// </summary>
/// <remarks>
///     One journey: the job walked at a desktop's width, then again on the page loaded afresh at a phone's. The words the
///     list says when the job ends are <c>UiWorkNoticesTests</c>' and <c>UiWorkBatchTests</c>' in <c>Rask.Ui.Tests</c>.
/// </remarks>
public sealed class WorkNoticesTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_bar_moves_with_the_row_and_the_bell_count_goes_once_the_ended_job_is_seen()
    {
        var board = new ScriptedWorkBoard();
        board.Set(Running(1200));
        await using var session = await HookSession.OpenAsync<WorkNoticesPage>(
            playwright, new() { ViewportSize = new() { Width = 1280, Height = 800 } },
            services: services => services.AddRaskCqrs().AddSingleton<IWorkBoard>(board),
            journey: nameof(WorkNoticesTests));
        var page = session.Page;

        // What the job processor does as a job moves: its row on the board, then the word that it moved.
        async Task Report(WorkReported work)
        {
            board.Set(work);
            await using var scope = session.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Publish(work, TestContext.Current.CancellationToken);
        }

        var bar = page.Locator("[data-ui-work-list-of] [role=progressbar]");

        foreach (var (width, height) in new[] { (1280, 800), (390, 844) })
        {
            await session.StepAsync($"at {width} px the bar follows the row and the bell's count goes once the ended job is seen", async () =>
            {
                if (width != 1280)
                {
                    // The job starts over on a page loaded afresh at this width: a bell that has seen nothing yet.
                    board.Set(Running(1200));
                    await page.SetViewportSizeAsync(width, height);
                    await page.ReloadAsync();
                }

                await Expect(bar).ToHaveAttributeAsync("aria-valuenow", "1200");
                await Expect(page.Locator("[data-ui-work-count]")).ToHaveTextAsync("1");

                // A job on another host: no word of it reaches this process, and the board's own poll moves the bar.
                board.Set(Running(2000));
                await Expect(bar).ToHaveAttributeAsync("aria-valuenow", "2000");

                await Report(Running(3000));
                await Expect(bar).ToHaveAttributeAsync("aria-valuenow", "3000");
                await Report(new WorkReported(Id(7), "Import of prices.csv", "5,000 rows kept", 5000, 5000, WorkState.Done, DateTime.UtcNow));
                await Expect(page.Locator("[data-ui-work-list-of] [data-ui-work=done]")).ToBeVisibleAsync();
                await Expect(page.Locator("[data-ui-work-count]")).ToHaveTextAsync("1");
                await page.Locator("[data-ui-work-bell]").ClickAsync();
                await Expect(page.Locator("[data-ui-work-flyout] [data-ui-work=done]")).ToBeVisibleAsync();
                await page.Keyboard.PressAsync("Escape");

                await Expect(page.Locator("[data-ui-work-count]")).ToHaveCountAsync(0);
                await Expect(page.Locator("[data-ui-work-bell]")).ToHaveAttributeAsync("aria-label", "Background work");
                Assert.Empty(session.PageErrors);
            });
        }
    }

    // The import, running, with this many of its 5,000 rows kept.
    private static WorkReported Running(int kept) =>
        new(Id(7), "Import of prices.csv", "importing rows", kept, 5000, WorkState.Running, DateTime.UtcNow);

    /// <summary>The rows a test hands the page: the job processor's board, with no jobs behind it.</summary>
    private sealed class ScriptedWorkBoard : IWorkBoard
    {
        private volatile IReadOnlyList<WorkReported> _work = [];

        public TimeSpan Every => TimeSpan.FromMilliseconds(200);

        public void Set(params WorkReported[] work) => _work = work;

        public Task<IReadOnlyList<WorkReported>> Mine(string? lane, CancellationToken cancellationToken) => Task.FromResult(_work);
    }

    // A job's id as a test names it: the nth, a version-7 Guid that reads as its number.
    private static Guid Id(int n) => new($"019ac4f0-5a00-7000-8000-{n:D12}");
}

/// <summary>An app's header with the bell, and the same work listed in the page.</summary>
public sealed partial class WorkNoticesPage : Component
{
    protected override Component? HeadAssets =>
        [Markup.Title["background work"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override Component? Render() =>
        Div.Attributes(("data-rask-ui-document", ""))[
            Ui.Header[Ui.Spacer, Ui.WorkNotices],
            Ui.Main[Ui.WorkList]
        ];
}
