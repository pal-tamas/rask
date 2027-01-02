using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The reported form, on the host it was reported from: a routed page under a layout with the toasts and the
///     leave dialog, mapped under a path base through the endpoint-routing overload, in Development.
/// </summary>
/// <remarks>
///     <c>SelectPickKeepsTypingTests</c> holds a one-page app to a diff a pick. The app that reported the whole
///     page still measured 98 KB a pick on a build with that fix, so this suite is its shape and its host: a
///     multiple listbox bound to a list of ids between other bound fields, each with an error slot.
///     <para>
///         Three journeys, one a host: replies as the server sends them — the diff a step is answered with, the
///         named listbox's posted field, and eight fresh fillings in a row; every reply 150 ms late — a slow morph,
///         and Escape straight after a pick; and every reply 150 ms late and whole.
///     </para>
/// </remarks>
[Collection(PathBaseCollection.Name)]
public sealed class FormBoundSelectPickTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Trigger = "[data-ui-select-button]";

    private static ILocator Option(IPage page, string name) =>
        page.Locator("[data-ui-option]").Filter(new() { HasText = name });

    private async Task<(HookSession Session, SocketFrames Frames)> OpenAsync(
        string page, string journey, bool slowReplies = false, bool wholePages = false)
    {
        SocketFrames? frames = null;
        var session = await HookSession.OpenAsync<RangeFormApp>(
            playwright, path: PathOf(page), pathBase: "/uj", environment: "Development", endpointRouting: true,
            live: wholePages ? static o => o.DiffMode = Rask.Core.Live.LiveDiffMode.DisabledFull : null,
            beforeLoad: async opened =>
            {
                frames = SocketFrames.Of(opened);
                if (slowReplies)
                {
                    await SlowRepliesAsync(opened);
                }
            },
            journey: journey);
        // Loading a page again over the guarded form with unsaved changes asks `beforeunload` (rask-hooks/leave.ts): the
        // journey leaves.
        session.Page.Dialog += (_, dialog) => _ = dialog.AcceptAsync();
        await Expect(session.Page.Locator("#ready")).ToHaveTextAsync("ready");

        return (session, frames!);
    }

    private static string PathOf(string page) => "/uj/ranges/" + page;

    // Another of the app's pages, or the same one again, on the same host: what the socket carried is counted
    // from the load, as it was for the page the journey opened on.
    private static async Task GoAsync(HookSession session, SocketFrames frames, string page)
    {
        frames.Clear();
        await session.Page.GotoAsync(session.BaseUrl + PathOf(page));
        await Expect(session.Page.Locator("#ready")).ToHaveTextAsync("ready");
    }

    // Waits for the page to have HEARD that the list is open before anything is pressed in it.
    private static async Task OpenListAsync(IPage page)
    {
        await page.ClickAsync(Trigger);
        await Expect(page.Locator(Trigger)).ToHaveAttributeAsync("aria-expanded", "true");
    }

    private static Task<string[]> PostedAsync(IPage page, string name) =>
        page.EvaluateAsync<string[]>("name => new FormData(document.querySelector('form')).getAll(name).map(String)", name);

    [Fact]
    public async Task Filling_the_reported_form_is_answered_in_diffs_and_saves_everything_every_time()
    {
        var (session, frames) = await OpenAsync("new", nameof(FormBoundSelectPickTests));
        await using var _ = session;
        var page = session.Page;

        foreach (var form in new[] { "new", "new-named" })
        {
            await session.StepAsync($"every step of filling the {form} form is answered with a diff of a few hundred bytes", async () =>
            {
                if (form != "new")
                {
                    await GoAsync(session, frames, form);
                }

                frames.Clear();

                await page.GetByLabel("Megnevezés").FillAsync("Keleti");
                await page.GetByLabel("Méret").FillAsync("600");
                await OpenListAsync(page);
                await Option(page, "Glock").ClickAsync();
                await Expect(page.Locator(Trigger)).ToHaveTextAsync("Glock");
                await Option(page, "Beretta").ClickAsync();
                await Expect(page.Locator(Trigger)).ToHaveTextAsync("2 selected");
                await Option(page, "Beretta").ClickAsync();
                await Expect(page.Locator(Trigger)).ToHaveTextAsync("Glock");
                await page.Keyboard.PressAsync("Escape");
                await Expect(page.Locator(Trigger)).ToHaveAttributeAsync("aria-expanded", "false");

                Assert.True(frames.FullPages.Count == 0, "A step was answered with the whole document:" + Environment.NewLine + frames.Trace());
                // A bound pick sends nothing at all now (rask-hooks/lib/list-held.ts): whatever is answered stays a few hundred bytes.
                Assert.InRange(frames.LargestReply, 0, 1_500);
            });
        }

        await session.StepAsync("a named listbox in the form posts one field a picked shelf, in the order of the list", async () =>
        {
            await GoAsync(session, frames, "new-named");
            var none = await PostedAsync(page, "shelves");

            await OpenListAsync(page);
            await Option(page, "Walther").ClickAsync();
            await Expect(page.Locator(Trigger)).ToHaveTextAsync("Walther");
            var one = await PostedAsync(page, "shelves");
            await Option(page, "Glock").ClickAsync();
            await Expect(page.Locator(Trigger)).ToHaveTextAsync("2 selected");
            var two = await PostedAsync(page, "shelves");
            await Option(page, "Walther").ClickAsync();
            await Expect(page.Locator(Trigger)).ToHaveTextAsync("Glock");
            var fewer = await PostedAsync(page, "shelves");

            Assert.Equal([string.Empty], none);
            Assert.Equal(["7f3c"], one);
            Assert.Equal(["7f1c", "7f3c"], two);
            Assert.Equal(["7f1c"], fewer);
        });

        // The acceptance case of the reader's last word (rask-owned.ts). Before it, roughly one run in two ended
        // with the list open again over the fields and the save button: the reply to the opening, rendered before
        // the server heard Escape, said "open", the runtime opened the list, and its toggle was followed as the
        // reader's. Eight fresh pages, because the window is a few milliseconds wide and no delay opens it reliably.
        for (var run = 1; run <= 8; run++)
        {
            var at = run;
            await session.StepAsync($"a form filled without a pause is saved with everything that was entered, run {at} of 8", async () =>
            {
                await GoAsync(session, frames, "new");

                await FillWithoutAPauseAsync(page);
                var open = await page.Locator(Trigger).GetAttributeAsync("aria-expanded");
                await page.ClickAsync("#save", new() { Timeout = 5_000 });

                await Expect(page.Locator("#saved")).ToHaveTextAsync("Keleti|7f1c|600|12||Nyitott");
                Assert.True(frames.FullPages.Count == 0, $"run {at}, list open {open}:" + Environment.NewLine + frames.Trace());
            });
        }
    }

    [Fact]
    public async Task A_form_filled_without_a_pause_saves_everything_when_every_reply_is_150_ms_late()
    {
        var (session, frames) = await OpenAsync("new-whole", nameof(FormBoundSelectPickTests) + "-slow", slowReplies: true);
        await using var _ = session;
        var page = session.Page;

        // The pick puts a <div> where a <span> was beside the fields: a morph of the parent they are all in.
        await session.StepAsync("a form filled without a pause saves everything when its pick is answered with a slow morph", async () =>
        {
            await FillWithoutAPauseAsync(page);
            await page.Locator("#save").FocusAsync();
            await page.Keyboard.PressAsync("Enter");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("Keleti|7f1c|600|12||Nyitott");
            Assert.True(frames.FullPages.Count == 0 && frames.Morphs.Count > 0, frames.Trace());
        });
        await session.StepAsync("Escape pressed straight after a pick leaves the list closed", async () =>
        {
            await GoAsync(session, frames, "new");

            await FillWithoutAPauseAsync(page);
            await page.ClickAsync("#save", new() { Timeout = 5_000 });

            await Expect(page.Locator("#saved")).ToHaveTextAsync("Keleti|7f1c|600|12||Nyitott");
            await Expect(page.Locator(Trigger)).ToHaveAttributeAsync("aria-expanded", "false");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
        });
    }

    // With every reply sent whole the pick's morph is the whole page instead, which is what the report was of.
    [Fact]
    public async Task A_form_filled_without_a_pause_saves_everything_when_every_reply_is_a_slow_whole_page()
    {
        var (session, frames) = await OpenAsync(
            "new-whole", nameof(FormBoundSelectPickTests) + "-slow-whole", slowReplies: true, wholePages: true);
        await using var _ = session;
        var page = session.Page;

        await session.StepAsync("a form filled without a pause saves everything when its pick is answered with a slow whole page", async () =>
        {
            await FillWithoutAPauseAsync(page);
            await page.Locator("#save").FocusAsync();
            await page.Keyboard.PressAsync("Enter");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("Keleti|7f1c|600|12||Nyitott");
            Assert.True(frames.FullPages.Count > 0, frames.Trace());
        });
    }

    private static async Task FillWithoutAPauseAsync(IPage page)
    {
        await page.ClickAsync(Trigger);
        await Option(page, "Glock").ClickAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.GetByLabel("Megnevezés").FillAsync("Keleti");
        await page.GetByLabel("Méret").FillAsync("600");
        await page.GetByLabel("Pályák").FillAsync("12");
        await page.GetByLabel("Típus").SelectOptionAsync("Nyitott");
    }

    // Every reply reaches the page 150 ms after the server sent it, in order: a server a network away.
    private static Task SlowRepliesAsync(IPage page) =>
        page.RouteWebSocketAsync(new Regex("/rask/ws"), socket =>
        {
            var server = socket.ConnectToServer();
            var last = Task.CompletedTask;
            socket.OnMessage(frame => server.Send(frame.Text!));
            server.OnMessage(frame => last = DeliverAsync(last, Task.Delay(150), socket, frame.Text!));
        });

    private static async Task DeliverAsync(Task before, Task due, IWebSocketRoute socket, string text)
    {
        await before;
        await due;
        socket.Send(text);
    }
}
