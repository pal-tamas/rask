using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Live;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // small test pages; their <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A bound control with no timing step, in a real browser over the real socket: nothing is sent while the
///     reader types, chooses or leaves, and everything they entered goes ahead of the next action.
/// </summary>
/// <remarks>
///     Eight journeys, each over a host of its own: (1) the form of plain Core controls — typing, Enter, a refused
///     submit, a live field, the leave guard, a tick, a pick and a date, a live select; (2) the same form drawn with
///     the kit's controls, which only forward to Core's — the typing steps of the first; (3) the Core form with every
///     render sent whole — a render from the server over typed text, and over a tick, a pick and a date; (4) the kit
///     form with every render sent whole — a render over typed text; (5) the form reported from downstream, every
///     render sent whole — filled in without a pause, and a reply landing mid-number; (6) the kit's chosen controls —
///     a checkbox and a switch, a group and two listboxes, presses ahead of the page, live picks, a refused Save,
///     the leave guard; (7, 8) a field and a select in no form, whose page puts another object behind them while the reader
///     is in them, with diffs and with every render sent whole.
///     Every step that needs an untouched form loads the page again, on the same host. "Nothing was sent" is counted
///     on the socket itself. The session fails any journey whose page raised an error nothing caught.
/// </remarks>
public sealed class DeferredBindTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Longer than Livewire's 150 ms and any debounce the page counts.
    private const int Wait = 400;

    [Fact]
    public async Task The_core_form_holds_what_is_typed_and_chosen_until_the_next_action()
    {
        await using var session = await HookSession.OpenAsync<DeferredCorePage>(
            playwright, beforeLoad: CountFrames, journey: nameof(DeferredBindTests) + "-core");
        AcceptLeaving(session);
        var page = session.Page;

        await TypingStepsAsync(session);
        await session.StepAsync("a checkbox, a select and a date say nothing when chosen and travel with Save", async () =>
        {
            await FreshAsync(session);
            var before = await SentAsync(page);
            await page.Locator("#agree").CheckAsync();
            await page.Locator("#plan").SelectOptionAsync("pro");
            await page.Locator("#day").FillAsync("2026-10-09");
            await page.Locator("#day").PressAsync("Tab");
            await page.WaitForTimeoutAsync(Wait);
            var whileChoosing = await SentAsync(page) - before;
            var choicesBeforeSave = await page.Locator("#choices").TextContentAsync();
            await page.ClickAsync("#save");

            await Expect(page.Locator("#choices")).ToHaveTextAsync("agree=True|plan=pro|day=2026-10-09");
            Assert.Equal(0, whileChoosing);
            Assert.Equal("agree=False|plan=free|day=", choicesBeforeSave);
        });
        await session.StepAsync("a live select is one round trip a pick and carries the text typed before it", async () =>
        {
            await FreshAsync(session);
            await page.Locator("#name").PressSequentiallyAsync("Barbara");

            var before = await SentAsync(page);
            await page.Locator("#topic").SelectOptionAsync("billing");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("heard=billing by Barbara");
            var forThePickAndTheName = await SentAsync(page) - before;
            await page.Locator("#topic").SelectOptionAsync("sales");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("heard=sales by Barbara");

            // The name that waited, then the pick. The second pick is alone.
            Assert.Equal(2, forThePickAndTheName);
            Assert.Equal(3, await SentAsync(page) - before);
        });
    }

    [Fact]
    public async Task The_kit_form_holds_what_is_typed_until_the_next_action()
    {
        await using var session = await HookSession.OpenAsync<DeferredKitPage>(
            playwright, beforeLoad: CountFrames, journey: nameof(DeferredBindTests) + "-kit");
        AcceptLeaving(session);

        await TypingStepsAsync(session);
    }

    // A render the reader did not ask for — a handler that finishes later, a push from the server. Nothing
    // flushed the fields first, and every render is sent whole here, so each one is a morph over fields that
    // hold text the server has never heard, none of them focused by then.
    [Fact]
    public async Task A_render_from_the_server_leaves_what_the_reader_entered_in_the_core_form()
    {
        await using var session = await HookSession.OpenAsync<DeferredCorePage>(
            playwright, live: o => o.DiffMode = LiveDiffMode.DisabledFull, journey: nameof(DeferredBindTests) + "-core-whole");
        AcceptLeaving(session);
        var page = session.Page;

        await RenderOverTypedTextStepAsync(session);
        await session.StepAsync("a render from the server leaves a tick, a pick and a date the reader made", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#later");
            await page.Locator("#agree").CheckAsync();
            await page.Locator("#plan").SelectOptionAsync("pro");
            await page.Locator("#day").FillAsync("2026-10-09");
            await page.Locator("#count").FocusAsync();
            await Expect(page.Locator("#ticked")).ToHaveTextAsync("ticks=1");
            var choicesAfterThePush = await page.Locator("#choices").TextContentAsync();

            await Expect(page.Locator("#agree")).ToBeCheckedAsync();
            await Expect(page.Locator("#plan")).ToHaveValueAsync("pro");
            await Expect(page.Locator("#day")).ToHaveValueAsync("2026-10-09");
            Assert.Equal("agree=False|plan=free|day=", choicesAfterThePush);
            await page.ClickAsync("#save");
            await Expect(page.Locator("#choices")).ToHaveTextAsync("agree=True|plan=pro|day=2026-10-09");
        });
    }

    [Fact]
    public async Task A_render_from_the_server_leaves_what_the_reader_typed_in_the_kit_form()
    {
        await using var session = await HookSession.OpenAsync<DeferredKitPage>(
            playwright, live: o => o.DiffMode = LiveDiffMode.DisabledFull, journey: nameof(DeferredBindTests) + "-kit-whole");
        AcceptLeaving(session);

        await RenderOverTypedTextStepAsync(session);
    }

    // No form, so no working copy: the page itself holds the object, and a re-read or a push replaces it with one that says
    // something else. The reader's is on screen all along and goes with the next action, to the object the page has by then.
    [Theory]
    [InlineData(LiveDiffMode.Auto, "diffs")]
    [InlineData(LiveDiffMode.DisabledFull, "whole")]
    public async Task What_is_entered_in_no_form_survives_the_page_putting_another_object_behind_the_fields(LiveDiffMode mode, string sent)
    {
        await using var session = await HookSession.OpenAsync<ReplacedModelPage>(
            playwright, live: o => o.DiffMode = mode, journey: nameof(DeferredBindTests) + "-replaced-" + sent);
        AcceptLeaving(session);
        var page = session.Page;

        await session.StepAsync("a text typed and left and a choice are kept over the new object's and reach it with the next press", async () =>
        {
            await Ready(page);
            await page.ClickAsync("#replace-later");
            await Expect(page.Locator("#waits")).ToHaveTextAsync("waiting");
            await page.Locator("#name").FillAsync("Ada");
            await page.Locator("#plan").SelectOptionAsync("team");
            await page.Locator("#say").FocusAsync();
            ReplacedModelPage.Replace();
            await Expect(page.Locator("#holds")).ToHaveTextAsync("Theirs|pro|billing");

            await Expect(page.Locator("#name")).ToHaveValueAsync("Ada");
            await Expect(page.Locator("#plan")).ToHaveValueAsync("team");
            await page.ClickAsync("#say");
            await Expect(page.Locator("#said")).ToHaveTextAsync("Ada|team|billing");
        });
        // A pick is sent as it is made, and what was typed ahead of it: read from the page as it was, in line behind the handler
        // that puts another object there. What was written over the old object's word is not put over the new one's unseen.
        await session.StepAsync("a text sent ahead by a pick, over an object that is gone by its turn, is not written over the new one's, and the reader is told", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#replace-later");
            await Expect(page.Locator("#waits")).ToHaveTextAsync("waiting");
            await page.Locator("#name").FillAsync("Ada");
            await page.GetByLabel("Sales").CheckAsync();
            ReplacedModelPage.Replace();

            await Expect(page.Locator("#holds")).ToHaveTextAsync("Theirs|pro|sales");
            await Expect(page.Locator("#name")).ToHaveValueAsync("Theirs");
            await Expect(page.GetByText("This changed meanwhile.")).ToBeVisibleAsync();
        });
        await session.StepAsync("a text still being typed goes on where it was", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#replace-later");
            await Expect(page.Locator("#waits")).ToHaveTextAsync("waiting");
            await page.Locator("#name").FillAsync("Ada");
            ReplacedModelPage.Replace();
            await Expect(page.Locator("#holds")).ToHaveTextAsync("Theirs|pro|billing");
            await page.Locator("#name").PressSequentiallyAsync(" L");
            await page.ClickAsync("#say");

            await Expect(page.Locator("#said")).ToHaveTextAsync("Ada L|pro|billing");
            await Expect(page.Locator("#name")).ToHaveValueAsync("Ada L");
        });
    }

    // The form two apps downstream lost values in: a text field, a multiple listbox over a list, two numbers,
    // a native select and a checkbox, filled in without a pause and saved. Every reply is the whole page here,
    // the worst case: each pick in the listbox, each tick and each choice is answered with one, over fields
    // that hold text the server has not heard — left behind, or still being typed into.
    [Fact]
    public async Task The_reported_form_reaches_the_handler_whole_though_every_reply_is_a_whole_page()
    {
        await using var session = await HookSession.OpenAsync<DeferredRangeFormPage>(
            playwright, live: o => o.DiffMode = LiveDiffMode.DisabledFull, journey: nameof(DeferredBindTests) + "-reported");
        AcceptLeaving(session);
        var page = session.Page;

        await session.StepAsync("a form filled in without a pause reaches the handler whole", async () =>
        {
            await Ready(page);
            await page.GetByLabel("Name").FillAsync("Range one");
            await OpenListAsync(page, "form");
            await page.Locator("[role=option]").Filter(new() { HasText = "Glock" }).ClickAsync();
            await page.Locator("[role=option]").Filter(new() { HasText = "Beretta" }).ClickAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.GetByLabel("Lanes").FillAsync("12");
            await page.GetByLabel("Size").FillAsync("600");
            await page.GetByLabel("Kind").SelectOptionAsync("outdoor");
            await page.GetByLabel("Open to visitors").CheckAsync();
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Range one|Glock,Beretta|12|600|outdoor|True");
            // Each of the two picks was in the list at once; Save wrote it no third time.
            await Expect(page.Locator("#list-writes")).ToHaveTextAsync("list-writes=2");
        });
        await session.StepAsync("a whole page reply that lands while a number is being typed leaves it and the fields already left", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#later");
            await page.GetByLabel("Name").FillAsync("Range two");
            await page.GetByLabel("Lanes").FillAsync("8");
            await page.GetByLabel("Size").PressSequentiallyAsync("45");
            await Expect(page.Locator("#ticked")).ToHaveTextAsync("ticks=1");
            var focused = await page.EvaluateAsync<string>("() => document.activeElement.getAttribute('name')");
            await page.GetByLabel("Size").PressSequentiallyAsync("0");

            Assert.Equal("Size", focused);
            await Expect(page.GetByLabel("Name")).ToHaveValueAsync("Range two");
            await Expect(page.GetByLabel("Lanes")).ToHaveValueAsync("8");
            await Expect(page.GetByLabel("Size")).ToHaveValueAsync("450");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Range two||8|450|indoor|False");
        });
    }

    [Fact]
    public async Task What_is_ticked_waits_for_the_next_action_and_what_is_picked_is_there_at_once()
    {
        await using var session = await HookSession.OpenAsync<DeferredChosenPage>(
            playwright, beforeLoad: CountFramesAndHoldReplies, journey: nameof(DeferredBindTests) + "-chosen");
        AcceptLeaving(session);
        var page = session.Page;

        await session.StepAsync("a kit checkbox and switch say nothing when flipped and travel with Save in its frame", async () =>
        {
            await Ready(page);
            var (before, framesBefore) = (await SentAsync(page), await FramesAsync(page));
            await page.GetByLabel("Agreed").CheckAsync();
            await page.GetByLabel("Notify").CheckAsync();
            await page.WaitForTimeoutAsync(Wait);
            var whileChoosing = await SentAsync(page) - before;
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=True|True||||");
            Assert.Equal(0, whileChoosing);
            // The two changes and the submit, in one frame.
            Assert.Equal(3, await SentAsync(page) - before);
            Assert.Equal(1, await FramesAsync(page) - framesBefore);
        });
        await session.StepAsync("a pick in a group, a select, a combobox and a list is in the model at once, told once, and carries what was typed before it", async () =>
        {
            await FreshAsync(session);
            await page.FillAsync("#note", "by the window");

            await page.GetByLabel("Pro").CheckAsync();
            await Expect(page.Locator("#model")).ToHaveTextAsync("model=pro|||");
            await Expect(page.Locator("#noted")).ToHaveTextAsync("by the window");
            await PickAsync(page, "#room-field", "Attic");
            await Expect(page.Locator("#model")).ToHaveTextAsync("model=pro|Attic||");
            await page.ClickAsync("#town-field [role=combobox]");
            await page.Locator("#town-field [role=option]").Filter(new() { HasText = "Porto" }).ClickAsync();
            await Expect(page.Locator("#model")).ToHaveTextAsync("model=pro|Attic|Porto|");
            await PickAsync(page, "#extras", "Breakfast");
            await page.Locator("#extras [role=option]").Filter(new() { HasText = "Parking" }).ClickAsync();
            await Expect(page.Locator("#model")).ToHaveTextAsync("model=pro|Attic|Porto|Breakfast,Parking");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("writes=5|after=5|handlers=0");

            // Picked again, it is no change; and Save writes none of them once more.
            await PickAsync(page, "#room-field", "Attic");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=False|False|pro|Attic|Porto|Breakfast,Parking");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("writes=5|after=5|handlers=1");
        });
        // A reader ahead of the line: the list is opened and two rows are pressed before the page has answered any
        // of it. The opening, the first pick and the second row lighting up are each a render of the list, so the
        // second press was read from a page three renders old by the time it is heard.
        await session.StepAsync("two rows pressed before the page answered the opening of the list are both picked", async () =>
        {
            await FreshAsync(session);
            await HeldReplies.HoldAsync(page);

            await page.ClickAsync("#extras [data-slot=select-trigger]");
            await page.Locator("#extras [role=option]").Filter(new() { HasText = "Breakfast" }).ClickAsync();
            await page.Locator("#extras [role=option]").Filter(new() { HasText = "Parking" }).ClickAsync();
            // The browser ticks both rows at once, whatever the page has not answered yet (rask-hooks/lib/list-sent.ts).
            await Expect(page.Locator("#extras [role=option][data-rask-list-coming=on]")).ToHaveTextAsync(["Breakfast", "Parking"]);
            await Expect(page.Locator("#extras [role=option][aria-selected=true]")).ToHaveCountAsync(0);
            await HeldReplies.ReleaseAsync(page);

            await Expect(page.Locator("#extras [data-slot=select-trigger]")).ToContainTextAsync("Breakfast, Parking");
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=False|False||||Breakfast,Parking");
        });
        await session.StepAsync("a refused Save keeps the picks and puts the message under the control it is about", async () =>
        {
            await FreshAsync(session);
            await PickAsync(page, "#room-field", "Basement");
            var messageAtThePick = await page.Locator("#room-field [data-slot=field-error]").CountAsync();
            await page.ClickAsync("#save");

            await Expect(page.Locator("#room-field [data-slot=field-error]")).ToHaveTextAsync("Not the basement.");
            await Expect(page.Locator("#room-field [data-slot=select-trigger]")).ToContainTextAsync("Basement");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
            Assert.Equal(0, messageAtThePick);
            await PickAsync(page, "#room-field", "Attic");
            await Expect(page.Locator("#room-field [data-slot=field-error]")).ToHaveCountAsync(0);
        });
        await session.StepAsync("a pick in a guarded form is an unsaved change", async () =>
        {
            await FreshAsync(session);
            var clean = await UnsavedAsync(page);

            await page.GetByLabel("Pro").CheckAsync();

            Assert.False(clean);
            await Expect(page.Locator("#model")).ToHaveTextAsync("model=pro|||");
            Assert.True(await UnsavedAsync(page));
        });
    }

    // What the Core form and the kit's, which only forwards to it, both walk: each step on an untouched form.
    private static async Task TypingStepsAsync(HookSession session)
    {
        var page = session.Page;

        await session.StepAsync("typing into three fields and leaving them sends nothing and Save carries all three", async () =>
        {
            await Ready(page);
            var before = await SentAsync(page);
            var framesBefore = await FramesAsync(page);
            await page.Locator("#name").PressSequentiallyAsync("Ada");
            await page.Locator("#notes").PressSequentiallyAsync("Two lines");
            await page.Locator("#age").PressSequentiallyAsync("36");
            await page.Locator("#age").PressAsync("Tab");
            await page.WaitForTimeoutAsync(Wait);
            var whileTyping = await SentAsync(page) - before;
            var modelWhileTyping = await page.Locator("#model").TextContentAsync();
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Ada|Two lines|36");
            Assert.Equal(0, whileTyping);
            Assert.Equal("name=|notes=|age=", modelWhileTyping);
            // One change a field, in the order they were typed into, then the submit: four things said, in one frame.
            Assert.Equal(4, await SentAsync(page) - before);
            Assert.Equal(1, await FramesAsync(page) - framesBefore);
        });
        await session.StepAsync("Enter in a field submits what was typed into it", async () =>
        {
            await FreshAsync(session);
            await page.Locator("#notes").PressSequentiallyAsync("Kept");
            await page.Locator("#name").PressSequentiallyAsync("Grace");
            await page.Locator("#name").PressAsync("Enter");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Grace|Kept|");
        });
        await session.StepAsync("a refused submit shows its message, which goes at the first key of the correction", async () =>
        {
            await FreshAsync(session);
            await page.Locator("#name").PressSequentiallyAsync("Al");
            var messagesWhileTyping = await page.Locator("#name-error").CountAsync();
            await page.Locator("#name").PressAsync("Enter");
            await Expect(page.Locator("#name-error")).ToHaveTextAsync("Name is too short.");

            var before = await SentAsync(page);
            await page.Locator("#name").PressSequentiallyAsync("a");
            await Expect(page.Locator("#name-error")).ToHaveCountAsync(0);
            await page.Locator("#name").PressSequentiallyAsync("n", new() { Delay = 30 });
            await page.WaitForTimeoutAsync(Wait);
            var sentByTheCorrection = await SentAsync(page) - before;

            Assert.Equal(0, messagesWhileTyping);
            // The first key said the message was stale. No value went with it, and none after it.
            Assert.Equal(1, sentByTheCorrection);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
            await page.Locator("#name").PressAsync("Enter");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Alan||");
        });
        await session.StepAsync("a live field is read back once typing has paused", async () =>
        {
            await FreshAsync(session);
            var before = await SentAsync(page);
            await page.Locator("#title").PressSequentiallyAsync("Hello", new() { Delay = 20 });
            await Expect(page.Locator("#title-out")).ToHaveTextAsync("title=Hello");
            await page.WaitForTimeoutAsync(Wait);

            Assert.Equal(1, await SentAsync(page) - before);
        });
        await session.StepAsync("a live field carries what was typed into the fields before it", async () =>
        {
            await FreshAsync(session);
            await page.Locator("#name").PressSequentiallyAsync("Margaret");
            await page.Locator("#title").PressSequentiallyAsync("Dr");

            await Expect(page.Locator("#title-out")).ToHaveTextAsync("title=Dr");
            await Expect(page.Locator("#model")).ToHaveTextAsync("name=Margaret|notes=|age=");
        });
        await session.StepAsync("the first keystroke in a field is an unsaved change to the leave guard and sends nothing", async () =>
        {
            await FreshAsync(session);
            await session.HooksLoadedAsync();
            var cleanBefore = !await UnsavedAsync(page);

            var before = await SentAsync(page);
            await page.Locator("#name").PressSequentiallyAsync("P");
            var unsaved = await UnsavedAsync(page);
            var sent = await SentAsync(page) - before;

            Assert.True(cleanBefore);
            Assert.True(unsaved);
            Assert.Equal(0, sent);
        });
    }

    private static Task RenderOverTypedTextStepAsync(HookSession session) =>
        session.StepAsync("a render from the server leaves what was typed and left, and Save still carries it", async () =>
        {
            var page = session.Page;
            await Ready(page);

            await page.ClickAsync("#later");
            await page.Locator("#name").PressSequentiallyAsync("Linus");
            await page.Locator("#notes").PressSequentiallyAsync("Unsent");
            await page.Locator("#age").PressSequentiallyAsync("55");
            await page.Locator("#count").FocusAsync();
            await Expect(page.Locator("#ticked")).ToHaveTextAsync("ticks=1");
            var modelAfterThePush = await page.Locator("#model").TextContentAsync();

            await Expect(page.Locator("#name")).ToHaveValueAsync("Linus");
            await Expect(page.Locator("#notes")).ToHaveValueAsync("Unsent");
            await Expect(page.Locator("#age")).ToHaveValueAsync("55");
            Assert.Equal("name=|notes=|age=", modelAfterThePush);
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Linus|Unsent|55");
        });

    private static async Task PickAsync(IPage page, string select, string option)
    {
        await OpenListAsync(page, select);
        await page.Locator(select + " [role=option]").Filter(new() { HasText = option }).ClickAsync();
    }

    // Open once the PAGE says so. The button's `aria-expanded` is the browser's own word, written at the press
    // (rask-toggle.ts): it is true before the page has heard that the list opened.
    private static async Task OpenListAsync(IPage page, string select)
    {
        await page.ClickAsync(select + " [data-slot=select-trigger]");
        await Expect(page.Locator(select + " [popover]")).ToBeVisibleAsync();
    }

    // What the page said over the socket, counted in the page: Playwright's own frame events arrive on its own
    // schedule, and a count read "now" must be the count now. The events of one task leave as one batch
    // (rask-batch.ts), so both are kept: the things said, and the frames they left in.
    private static Task CountFrames(IPage page) => page.AddInitScriptAsync(
        """
        window.__sent = 0;
        window.__frames = 0;
        const send = WebSocket.prototype.send;
        WebSocket.prototype.send = function (data) {
            const frame = JSON.parse(data);
            window.__sent += frame.type === "batch" ? frame.events.length : 1;
            window.__frames++;
            return send.call(this, data);
        };
        """);

    // The count wraps what the page sends and the hold what it hears, so the two sit side by side; nothing is
    // held until a step says so.
    private static async Task CountFramesAndHoldReplies(IPage page)
    {
        await CountFrames(page);
        await HeldReplies.Install(page);
    }

    private static Task<int> SentAsync(IPage page) => page.EvaluateAsync<int>("() => window.__sent");

    private static Task<int> FramesAsync(IPage page) => page.EvaluateAsync<int>("() => window.__frames");

    // The page is live once a press reaches the server and comes back.
    private static async Task Ready(IPage page)
    {
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");
    }

    // The page loaded again on the same host, for a step that needs an untouched form: a new instance, a new
    // socket and the page's own counts from nothing.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await Ready(session.Page);
    }

    // Loading the page again over a form with unsaved changes asks `beforeunload` (rask-hooks/leave.ts): the journey
    // leaves. Once a journey, as it opens.
    private static void AcceptLeaving(HookSession session) =>
        session.Page.Dialog += (_, dialog) => _ = dialog.AcceptAsync();

    private static Task<bool> UnsavedAsync(IPage page) =>
        page.EvaluateAsync<bool>("() => { const ask = window.confirm; let asked = false; window.confirm = () => { asked = true; return true; }; window.__raskHookSeam.leave(); window.confirm = ask; return asked; }");
}

internal sealed class Profile
{
    public string Name { get; set; } = "";

    public string Notes { get; set; } = "";

    public int? Age { get; set; }

    public string Title { get; set; } = "";

    public bool Agreed { get; set; }

    public string Plan { get; set; } = "free";

    public DateOnly? Day { get; set; }

    public string Topic { get; set; } = "";

    public static Validate<string> TooShort { get; } =
        value => value.Length is > 0 and < 3 ? ["Name is too short."] : [];

    public string Typed => $"name={Name}|notes={Notes}|age={Age}";

    public string Chosen => $"agree={Agreed}|plan={Plan}|day={Day:yyyy-MM-dd}";
}

/// <summary>A form of plain Core controls with no timing step, one live field, one live select, and a render that comes later.</summary>
public sealed partial class DeferredCorePage : Component
{
    private readonly Profile _profile = new();
    private string _saved = "";
    private string _heard = "";
    private int _ticks;
    private int _count;
    private bool _ready;

    protected override Component? HeadAssets => Markup.Title["deferred bind, core"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("model")[_profile.Typed],
        P.Id("choices")[_profile.Chosen],
        P.Id("title-out")[$"title={_profile.Title}"],
        P.Id("heard")[$"heard={_heard}"],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("ticked")[$"ticks={_ticks}"],
        P.Id("counted")[$"count={_count}"],
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Button.Id("later").OnClick(TickLater)["later"],
        Button.Id("count").OnClick(() => _count++)["count"],
        Form.Model(_profile).OnSubmit(Save).NoValidate(true).ConfirmLeave("Leave without saving?")[
            Input.Bind(() => _profile.Name).Id("name").Validate(Profile.TooShort),
            Validation.Message.Template(messages => P.Id("name-error")[messages[0]]).For(() => _profile.Name),
            Textarea.Bind(() => _profile.Notes).Id("notes"),
            Input.Bind(() => _profile.Age).Id("age"),
            Input.Bind(() => _profile.Title).Id("title").Live(),
            Input.Bind(() => _profile.Agreed).Id("agree"),
            Select.Bind(() => _profile.Plan).Id("plan")[Option.Value("free")["Free"], Option.Value("pro")["Pro"]],
            Input.Bind(() => _profile.Day).Id("day"),
            Select.Bind(() => _profile.Topic).Id("topic").Live().AfterBind(topic => { _heard = $"{topic} by {_profile.Name}"; })[
                Option.Value("")["—"], Option.Value("billing")["Billing"], Option.Value("sales")["Sales"]
            ],
            Button.Type(ButtonType.Submit).Id("save")["save"]
        ]
    ];

    // Renders after the reader has gone on to type: a render nothing they did just now asked for.
    private async Task TickLater()
    {
        await Task.Delay(300);
        _ticks++;
    }

    private void Save(Profile profile) => _saved = $"{profile.Name}|{profile.Notes}|{profile.Age}";
}

/// <summary>Two fields in no form over an object the page replaces, with another that says something else, when the test says so.</summary>
public sealed partial class ReplacedModelPage : Component
{
    private static TaskCompletionSource _replace = new();
    private Profile _profile = new() { Name = "First" };
    private string _said = "";
    private bool _waits;
    private bool _ready;

    internal static void Replace() => _replace.SetResult();

    protected override Component? HeadAssets => Markup.Title["deferred bind, another object"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("holds")[$"{_profile.Name}|{_profile.Plan}|{_profile.Topic}"],
        P.Id("said")[_said],
        P.Id("waits")[_waits ? "waiting" : ""],
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Button.Id("replace-later").OnClick(ReplaceLater)["replace later"],
        Input.Bind(() => _profile.Name).Id("name"),
        Select.Bind(() => _profile.Plan).Id("plan")[Option.Value("free")["Free"], Option.Value("pro")["Pro"], Option.Value("team")["Team"]],
        Ui.RadioGroup.Bind(() => _profile.Topic)[
            Ui.RadioGroupItem.Value("billing").Id("billing"), Ui.FieldLabel.For("billing")["Billing"],
            Ui.RadioGroupItem.Value("sales").Id("sales"), Ui.FieldLabel.For("sales")["Sales"]],
        Button.Id("say").OnClick(() => _said = $"{_profile.Name}|{_profile.Plan}|{_profile.Topic}")["say"]
    ];

    // Answers at once, and replaces the object once the test says so: a render nothing the reader did asked for.
    private async Task ReplaceLater()
    {
        _replace = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _waits = true;
        await _replace.Task;
        _profile = new Profile { Name = "Theirs", Plan = "pro", Topic = "billing" };
    }
}

/// <summary>The same form drawn with the kit's controls, which forward every timing step to Core's.</summary>
public sealed partial class DeferredKitPage : Component
{
    private readonly Profile _profile = new();
    private string _saved = "";
    private int _ticks;
    private int _count;
    private bool _ready;

    protected override Component? HeadAssets => Markup.Title["deferred bind, kit"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("model")[_profile.Typed],
        P.Id("title-out")[$"title={_profile.Title}"],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("ticked")[$"ticks={_ticks}"],
        P.Id("counted")[$"count={_count}"],
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Button.Id("later").OnClick(TickLater)["later"],
        Button.Id("count").OnClick(() => _count++)["count"],
        Form.Model(_profile).OnSubmit(Save).NoValidate(true).ConfirmLeave("Leave without saving?")[
            Ui.Input.Bind(() => _profile.Name).Id("name").Validate(Profile.TooShort),
            Validation.Message.Template(messages => P.Id("name-error")[messages[0]]).For(() => _profile.Name),
            Ui.Field[Ui.Textarea.Bind(() => _profile.Notes).Id("notes")],
            Ui.Field[Ui.Input.Bind(() => _profile.Age).Id("age")],
            Ui.Field[Ui.Input.Bind(() => _profile.Title).Id("title").Live()],
            Ui.Button.Submit.Id("save")["save"]
        ]
    ];

    private async Task TickLater()
    {
        await Task.Delay(300);
        _ticks++;
    }

    private void Save(Profile profile) => _saved = $"{profile.Name}|{profile.Notes}|{profile.Age}";
}

/// <summary>
///     The form reported from downstream, drawn with the kit: text, a multiple listbox over a list, two numbers,
///     a native select, a checkbox, and a render that comes later.
/// </summary>
public sealed partial class DeferredRangeFormPage : Component
{
    private static readonly string[] Shelves =
    [
        "Glock", "Beretta", "Walther", "Sig Sauer", "Colt", "Ruger", "Smith & Wesson", "Heckler & Koch", "CZ",
        "Springfield", "Taurus", "Kimber", "Steyr",
    ];

    private readonly Range _form = new();
    private string _saved = "";
    private int _ticks;
    private bool _ready;

    protected override Component? HeadAssets => Markup.Title["deferred bind, the reported form"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("saved")[$"saved={_saved}"],
        P.Id("ticked")[$"ticks={_ticks}"],
        P.Id("list-writes")[$"list-writes={_form.IdsWritten}"],
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Button.Id("later").OnClick(TickLater)["later"],
        Form.Model(_form).OnSubmit(Save).ConfirmLeave("Leave without saving?")[
            Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _form.Name)],
            Ui.Field[
                Ui.FieldLabel["Shelves"],
                Ui.Select.Bind(() => _form.Ids)[
                    Ui.SelectTrigger[Ui.SelectValue.Placeholder("Choose…")],
                    Ui.SelectContent[Shelves.Select(shelf => Ui.SelectItem.Key(shelf).Value(shelf)[shelf])]]
            ],
            Ui.Field[Ui.FieldLabel["Lanes"], Ui.Input.Bind(() => _form.Lanes).Type(InputType.Number)],
            Ui.Field[Ui.FieldLabel["Size"], Ui.Input.Bind(() => _form.Size).Type(InputType.Number)],
            Ui.Field[
                Ui.FieldLabel["Kind"],
                Ui.NativeSelect.Bind(() => _form.Kind)[Ui.NativeSelectOption.Value("indoor")["Indoor"], Ui.NativeSelectOption.Value("outdoor")["Outdoor"]]
            ],
            Ui.Field[Ui.FieldLabel["Open to visitors"], Ui.Checkbox.Bind(() => _form.Open)],
            Ui.Button.Submit.Id("save")["Save"]
        ]
    ];

    private async Task TickLater()
    {
        await Task.Delay(400);
        _ticks++;
    }

    private void Save() =>
        _saved = $"{_form.Name}|{string.Join(',', _form.Ids)}|{_form.Lanes}|{_form.Size}|{_form.Kind}|{_form.Open}";

    private sealed class Range
    {
        public string Name { get; set; } = "";

        public int IdsWritten { get; private set; }

        public List<string> Ids
        {
            get;
            set
            {
                field = value;
                IdsWritten++;
            }
        } = [];

        public int? Lanes { get; set; }

        public int? Size { get; set; }

        public string Kind { get; set; } = "indoor";

        public bool Open { get; set; }
    }
}

/// <summary>
///     The kit's chosen controls in one guarded form: a checkbox and a switch (one element each), a radio group,
///     a listbox and a multiple listbox the kit draws. The page counts what it was told: member writes,
///     <c>AfterBind</c> calls and its own handlers.
/// </summary>
public sealed partial class DeferredChosenPage : Component
{
    private readonly Stay _stay = new();
    private string _saved = "";
    private int _after;
    private int _handlers;
    private bool _ready;

    protected override Component? HeadAssets => Markup.Title["deferred bind, the kit's chosen controls"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("saved")[$"saved={_saved}"],
        P.Id("model")[$"model={_stay.Plan}|{_stay.Room}|{_stay.Town}|{string.Join(',', _stay.Extras)}"],
        P.Id("noted")[_stay.Note],
        P.Id("heard")[$"writes={_stay.Written}|after={_after}|handlers={_handlers}"],
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Form.Model(_stay).OnSubmit(Save).ConfirmLeave("Leave without saving?")[
            Ui.Field[Ui.Checkbox.Bind(() => _stay.Agreed), Ui.FieldLabel["Agreed"]],
            Ui.Field[Ui.Switch.Bind(() => _stay.Notify), Ui.FieldLabel["Notify"]],
            Ui.Field[Ui.FieldLabel["Note"], Ui.Input.Bind(() => _stay.Note).Id("note")],
            Ui.RadioGroup.Bind(() => _stay.Plan).AfterBind(_ => _after++)[
                Ui.RadioGroupItem.Value("pro").Id("pro"), Ui.FieldLabel.For("pro")["Pro"],
                Ui.RadioGroupItem.Value("team").Id("team"), Ui.FieldLabel.For("team")["Team"]
            ],
            Div.Id("room-field")[
                Ui.Field[
                    Ui.FieldLabel["Room"],
                    Ui.Select.Bind(() => _stay.Room).Validate(room => room == "Basement" ? ["Not the basement."] : []).AfterBind(_ => _after++)[
                        Ui.SelectTrigger[Ui.SelectValue.Placeholder("Choose…")],
                        Ui.SelectContent[Ui.SelectItem.Value("Attic")["Attic"], Ui.SelectItem.Value("Basement")["Basement"]]]
                ]
            ],
            Div.Id("town-field")[Ui.Field[Ui.FieldLabel["Town"], Ui.Combobox.Bind(() => _stay.Town).Items(["Oslo", "Porto"]).AfterBind(_ => _after++)]],
            Div.Id("extras")[
                Ui.Field[
                    Ui.FieldLabel["Extras"],
                    Ui.Select.Bind(() => _stay.Extras).AfterBind(_ => _after++)[
                        Ui.SelectTrigger[Ui.SelectValue.Placeholder("Choose…")],
                        Ui.SelectContent[Ui.SelectItem.Value("Breakfast")["Breakfast"], Ui.SelectItem.Value("Parking")["Parking"]]]
                ]
            ],
            Ui.Button.Submit.Id("save")["Save"]
        ]
    ];

    private void Save()
    {
        _handlers++;
        _saved = $"{_stay.Agreed}|{_stay.Notify}|{_stay.Plan}|{_stay.Room}|{_stay.Town}|{string.Join(',', _stay.Extras)}";
    }

    private sealed class Stay
    {
        public int Written { get; private set; }

        public bool Agreed { get; set; }

        public bool Notify { get; set; }

        public string Note { get; set; } = "";

        public string Town
        {
            get;
            set
            {
                field = value;
                Written++;
            }
        } = "";

        public string Plan
        {
            get;
            set
            {
                field = value;
                Written++;
            }
        } = "";

        public string Room
        {
            get;
            set
            {
                field = value;
                Written++;
            }
        } = "";

        public List<string> Extras
        {
            get;
            set
            {
                field = value;
                Written++;
            }
        } = [];
    }
}
