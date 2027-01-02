using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A deploy in the middle of a save: the host that runs it goes, and the page is rebuilt on the next one, which is sent the
///     submit again and cannot know what became of it. It runs nothing, and the form takes the reader's next press.
/// </summary>
/// <remarks>What the page kept is what a rebuilt page keeps (docs/live): its count of saves starts again there.</remarks>
[Collection("SubmitOncePage")] // its held save and its count are the process's: one class at a time
public sealed class SubmitAcrossADeployTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_the_old_host_runs_ends_once_and_the_form_is_free_on_the_new_one(bool endsBeforeTheOldHostGoes)
    {
        using var keys = new KeyRing();
        await using var next = await StartAsync(keys, TimeSpan.FromMilliseconds(200));
        var old = await StartAsync(keys, endsBeforeTheOldHostGoes ? TimeSpan.FromSeconds(20) : TimeSpan.FromMilliseconds(200));
        await using var relay = new Relay(old.BaseUrl);
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(SubmitAcrossADeployTests) + (endsBeforeTheOldHostGoes ? "-ends" : "-outlasts"), new());
        var page = journey.Page;
        var saved = SubmitOncePage.SavesInAll;
        var going = Task.CompletedTask;

        await journey.StepAsync("a long save is under way", async () =>
        {
            while (SubmitOncePage.Finish.Wait(0))
            {
                // A release a failed test left behind finishes nothing here.
            }

            await page.GotoAsync(relay.Address + "/submit-once");
            await page.ClickAsync("#held");
            await Expect(page.Locator("#mode")).ToHaveTextAsync("held");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#save")).ToBeDisabledAsync();
        });

        await journey.StepAsync("the next host takes the address and the old one goes", async () =>
        {
            relay.Behind(next.BaseUrl);
            going = old.DisposeAsync().AsTask();
            if (endsBeforeTheOldHostGoes)
            {
                SubmitOncePage.Finish.Release();
            }

            await going;
        });

        await journey.StepAsync("the page is rebuilt with its form free", async () =>
        {
            await Expect(page.Locator("#mode")).ToHaveTextAsync("fast", new() { Timeout = 30_000 });
            await Expect(page.Locator("#save")).ToBeEnabledAsync();
            await Expect(page.Locator("#save[data-loading]")).ToHaveCountAsync(0);
        });

        await journey.StepAsync("the save ends once, and the next press saves once more", async () =>
        {
            if (!endsBeforeTheOldHostGoes)
            {
                SubmitOncePage.Finish.Release();
            }

            await WaitFor(() => SubmitOncePage.SavesInAll > saved);
            await SubmitOnceJourneys.SavedInAllAsync(page, 0);
            Assert.Equal(saved + 1, SubmitOncePage.SavesInAll);

            await page.ClickAsync("#save");

            await SubmitOnceJourneys.SavedInAllAsync(page, 1);
            Assert.Equal(saved + 2, SubmitOncePage.SavesInAll);
        });
    }

    // Bounded by the test runner's own hang ceiling: what is waited for is the save's end, not a duration.
    private static async Task WaitFor(Func<bool> until)
    {
        while (!until())
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static Task<LiveServerHost> StartAsync(KeyRing keys, TimeSpan drain) =>
        LiveServerHost.StartAsync<SubmitOncePage>(
            blockWebSockets: false,
            server: options => options.ShutdownDrainTimeout = drain,
            services: services => services.AddDataProtection().SetApplicationName("deploy").PersistKeysToFileSystem(keys.Folder));

    // The keys two hosts of one app share, so the next one reads the records the old one sealed.
    private sealed class KeyRing : IDisposable
    {
        public DirectoryInfo Folder { get; } = Directory.CreateTempSubdirectory("rask-keys");

        public void Dispose() => Folder.Delete(recursive: true);
    }
}
