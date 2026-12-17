using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's feedback components (callout, progress, skeleton, toast and tooltip) on their pages in the UI tab, in a
///     browser: three journeys, the still pages, the toast page and the tooltip page, each page loaded once.
/// </summary>
/// <remarks>
///     What they render — a progress bar's role and the share it writes, a tooltip naming its trigger by reference as
///     a tooltip — is <c>Rask.Ui.Tests</c>' <c>UiProgressTests</c> and <c>UiTooltipTests</c>.
/// </remarks>
public sealed class UiKitFeedbackTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_old_feedback_page_leads_to_progress_and_the_progress_skeleton_and_callout_pages_draw_and_answer() => RunAsync(async () =>
    {
        await StepAsync("the old feedback page sends the reader on to the progress page", async () =>
        {
            await Page.GotoAsync($"{Docs}/ui/feedback/");

            await Expect(Page).ToHaveURLAsync(new Regex("/ui/progress/$"),
                new PageAssertionsToHaveURLOptions { Timeout = 30_000 });
            await Expect(Page.Locator("main h1")).ToContainTextAsync("Progress",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await WaitForInteractiveAsync();
        });

        await StepAsync("every progress example renders with a real size", () =>
            AssertRealSizesAsync("ui-progress|ui-progress-max|ui-progress-color|ui-progress-height|ui-progress-label|ui-progress-controlled"));

        await StepAsync("a progress bar announces a new value and draws that share of its track", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-progress-controlled']");
            var progress = scope.Locator("[data-testid='ui-progress-storage']");
            await Expect(progress).ToHaveAttributeAsync("aria-valuenow", "62");

            await scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "+10" }).ClickAsync();

            // The announced value, and the bar: 72% of the track once the 300ms move has finished.
            await Expect(progress).ToHaveAttributeAsync("aria-valuenow", "72");
            // Waited on, not timed: a loaded runner can still be mid-move 400ms after the click.
            await progress.EvaluateAsync("p => Promise.all(p.getAnimations({ subtree: true }).map(a => a.finished))");
            var track = await progress.BoundingBoxAsync();
            var bar = await progress.Locator("div").BoundingBoxAsync();
            Assert.Equal(0.72, Math.Round(bar!.Width / track!.Width, 2));
        });

        await StepAsync("every skeleton example renders with a real size", async () =>
        {
            await OpenUiPageAsync("skeleton", "Skeleton");

            await AssertRealSizesAsync("ui-skeleton|ui-skeleton-lines|ui-skeleton-animation|ui-skeleton-table|ui-skeleton-chart");
        });

        await StepAsync("a shimmering skeleton is drawn at the call site's size and its light is moving", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-skeleton']");
            await Expect(Page.Locator("[data-testid^='ui-skeleton'] [data-ui-skeleton-group]")).ToHaveCountAsync(3);

            // The avatar is the call site's size, and the group's shimmer reached it: a ::before running the
            // kit's keyframe is the check that both the utilities and the keyframe are in the compiled sheet.
            var avatar = scope.Locator("[data-ui-skeleton]").First;
            var box = await avatar.BoundingBoxAsync();
            Assert.Equal(40, box!.Width);
            Assert.Equal(40, box.Height);
            Assert.Equal(
                "ui-shimmer 2s",
                await avatar.EvaluateAsync<string>(
                    "el => { const s = getComputedStyle(el, '::before'); return s.animationName + ' ' + s.animationDuration; }"));
        });

        await StepAsync("every Flux callout example is drawn by the kit's sheet, with inline actions beside the content", async () =>
        {
            await OpenUiPageAsync("callout", "Callout");

            // Flux's page, example for example: 3 basics, 3 with actions, 2 dismissible, 4 variants, 18 colours
            // and 4 spotlights. None announces itself — they are all on the page when it loads.
            var scope = Page.Locator("[data-testid^='ui-callout-']");
            await Expect(scope.Locator("[data-ui-callout]")).ToHaveCountAsync(34, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await Expect(scope.Locator("[data-ui-callout][role]")).ToHaveCountAsync(0);

            // The kit's sheet reached the page: a danger callout is red-50 with a 12px corner, not an unstyled div.
            var danger = Page.Locator("[data-testid='ui-callout-variants'] [data-ui-callout]").Last;
            Assert.Equal("12px", await danger.EvaluateAsync<string>("e => getComputedStyle(e).borderTopLeftRadius"));
            Assert.NotEqual("rgba(0, 0, 0, 0)", await danger.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor"));

            // Inline puts the actions beside the content: the button's top is above the heading's bottom.
            var inline = Page.Locator("[data-testid='ui-callout-inline-actions'] [data-ui-callout]").First;
            var heading = await inline.Locator("[data-slot='heading']").BoundingBoxAsync();
            var action = await inline.Locator("[data-slot='actions'] button").First.BoundingBoxAsync();
            Assert.True(action!.Y < heading!.Y + heading.Height, "the inline actions were stacked under the heading.");
        });

        await StepAsync("a dismissed callout leaves, and the page brings it back", async () =>
        {
            // Dismissing is the page's: the control is the callout's, the field it clears is the demo's.
            var dismissible = Page.Locator("[data-testid='ui-callout-dismissible']");

            await dismissible.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Dismiss" }).First.ClickAsync();
            await Expect(dismissible.Locator("[data-ui-callout]")).ToHaveCountAsync(1);
            await dismissible.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Show them again" }).ClickAsync();

            await Expect(dismissible.Locator("[data-ui-callout]")).ToHaveCountAsync(2);
        });
    });

    [Fact]
    public Task Toasts_show_in_the_top_layer_stacked_go_on_time_and_stack_in_a_group_under_the_pointer() => RunAsync(async () =>
    {
        await OpenUiPageAsync("toast", "Toast");
        var toast = Page.Locator("[data-ui-toast] > [data-ui-toast-dialog]");

        await StepAsync("every toast example renders with a real size", () =>
            AssertRealSizesAsync("ui-toast|ui-toast-heading|ui-toast-variants|ui-toast-actions|ui-toast-links|ui-toast-duration|ui-toast-permanent|ui-toast-placement"));

        await StepAsync("a raised toast stacks under the one before, in the top layer, and each close button takes its own down", async () =>
        {
            await Page.Locator("#toast-permanent").ClickAsync();
            await Page.Locator("#toast-success").ClickAsync();

            // Toasts stack: the success toast is laid out under the permanent one, nearest the corner.
            await Expect(toast).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });
            await Expect(toast.Last).ToHaveAttributeAsync("data-variant", "success");
            await Expect(toast.Last).ToContainTextAsync("Post created");
            // A popover the runtime showed, so it is over an open dialog rather than under it.
            Assert.True(await Page.Locator("[data-ui-toast]").EvaluateAsync<bool>("host => host.matches(':popover-open')"));

            await toast.Last.Locator("[data-rask-dismiss]").ClickAsync();
            await Expect(toast).ToHaveCountAsync(1);
            await Expect(toast).Not.ToHaveAttributeAsync("data-variant", "success");
            await toast.Locator("[data-rask-dismiss]").ClickAsync();
            await Expect(toast).ToHaveCountAsync(0);
        });

        await StepAsync("a timed toast goes by itself, a permanent one stays, and Escape takes it down", async () =>
        {
            await Page.Locator("#toast-brief").ClickAsync();
            await Expect(toast).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            // One second, then the fade, then the runtime presses its close button.
            await Expect(toast).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });

            await Page.Locator("#toast-permanent").ClickAsync();
            await Expect(toast).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Page.WaitForTimeoutAsync(2_500);
            await Expect(toast).ToHaveCountAsync(1);

            // Escape takes a toast on its own down.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(toast).ToHaveCountAsync(0);
        });

        await StepAsync("a toast with focus inside it still goes on time", async () =>
        {
            // The five-second toast, not the one-second one: on a busy runner the one-second toast had gone before the
            // focus reached it, and the focus then waited 30 s for a button that was no longer there.
            await Page.Locator("#toast-plain").ClickAsync();
            await Expect(toast).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            // Measured on Flux: focus holds nothing. The pointer is parked where it is over no toast.
            await Page.Mouse.MoveAsync(2, 2);
            await toast.Locator("[data-rask-dismiss]").FocusAsync();

            // Held, it would stay for good; on time, it is gone once its five seconds and its fade have run.
            await Expect(toast).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });
        });

        // The stack layout is the page's from here on: every toast after this opens in the group.
        var toasts = Page.Locator("[data-ui-toast-group] > [data-ui-toast-dialog]");

        await StepAsync("the pointer over a stack holds every toast in it, and each goes once it has left", async () =>
        {
            await Page.Locator("#toast-layout-stack").ClickAsync();

            // Two five-second toasts, and the pointer on the front one well before either has run out. Not the
            // one-second toast: on a slow runner the two clicks and the hover outlast it, and the older one is caught
            // part-way through its fade, where the pointer rightly holds it.
            await Page.Locator("#toast-plain").ClickAsync();
            await Page.Locator("#toast-plain").ClickAsync();
            await Expect(toasts).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });
            await toasts.Nth(0).Locator("> div").HoverAsync();
            await Page.WaitForTimeoutAsync(6000);

            // Past both countdowns and their fades, both are there and neither has faded: the one the pointer is not on
            // is held too.
            await Expect(toasts).ToHaveCountAsync(2);
            Assert.Equal(
                ["1", "1"],
                await toasts.EvaluateAllAsync<string[]>("all => all.map(toast => getComputedStyle(toast.firstElementChild).opacity)"));
            await Page.Mouse.MoveAsync(2, 2);
            await Expect(toasts).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });
        });

        await StepAsync("inside a group toasts stack behind the newest and open under the pointer", async () =>
        {
            // Last: the two permanent toasts stay.
            await Page.Locator("#toast-permanent").ClickAsync();
            await Page.Locator("#toast-permanent").ClickAsync();
            await Expect(toasts).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });

            // A deck: the older one settles ten pixels up and five percent narrower, behind the front one.
            await Page.WaitForFunctionAsync(
                """
                () => {
                    const [front, behind] = [...document.querySelectorAll('[data-ui-toast-group] > [data-ui-toast-dialog] > div')]
                        .map(card => card.getBoundingClientRect());
                    return Math.abs(front.top - behind.top - 10) < 0.5 && Math.abs(behind.width - front.width * 0.95) < 0.5;
                }
                """);

            // Under the pointer each sits on the one in front of it.
            await toasts.Nth(0).HoverAsync();
            await Page.WaitForFunctionAsync(
                """
                () => {
                    const cards = document.querySelectorAll('[data-ui-toast-group] > [data-ui-toast-dialog] > div');
                    return cards[1].getBoundingClientRect().bottom <= cards[0].getBoundingClientRect().top;
                }
                """);
        });
    });

    [Fact]
    public Task A_tooltip_shows_under_the_pointer_and_on_keyboard_focus_on_every_side_and_goes_on_Escape_or_a_press() => RunAsync(async () =>
    {
        await OpenUiPageAsync("tooltip", "Tooltip");
        var tooltip = Page.Locator("[data-testid='ui-tooltip'] [data-ui-tooltip]").First;
        var trigger = tooltip.Locator("button");
        var content = tooltip.Locator("[data-ui-tooltip-content]");

        await StepAsync("every tooltip example renders with a real size", () =>
            AssertRealSizesAsync("ui-tooltip|ui-tooltip-info|ui-tooltip-positions|ui-tooltip-align|ui-tooltip-kbd|ui-tooltip-disabled"));

        await StepAsync("a tooltip shows beside its trigger on hover, names an icon button, and goes when the pointer leaves", async () =>
        {
            // Mid-viewport, so a tooltip has room on the side it was asked for and does not flip.
            await CentreAsync("ui-tooltip");
            await Expect(content).ToBeHiddenAsync();

            await trigger.HoverAsync();

            // Shown at once, above the trigger and centred on it, Flux's 5px away.
            await Expect(content).ToBeVisibleAsync();
            await Expect(content).ToHaveTextAsync("Settings");
            var gap = await tooltip.EvaluateAsync<double[]>(
                @"el => { const t = el.firstElementChild.getBoundingClientRect(), c = el.lastElementChild.getBoundingClientRect();
                          return [t.top - c.bottom, (c.left + c.right) / 2 - (t.left + t.right) / 2]; }");
            Assert.Equal(5, gap[0], 1);
            Assert.Equal(0, gap[1], 1);
            // What a screen reader hears: with no text of its own, the button is named by it.
            await Expect(trigger).ToHaveAccessibleNameAsync("Settings");

            await Page.Mouse.MoveAsync(2, 2);
            await Expect(content).ToBeHiddenAsync();
        });

        // The hooks are not in rask.wasm.js: the runtime fetches them from beside itself when a page asks for one
        // (docs/js-interop-runtime.md, "How the hooks load"). In a WebAssembly app that is a classic script next to
        // the module, and however many hooked elements and renders a page sees, it is asked for once.
        await StepAsync("the behaviour hooks were fetched once from beside the runtime", async () =>
        {
            var requested = await Page.EvaluateAsync<string[]>(
                "() => performance.getEntriesByType('resource').map(e => new URL(e.name).pathname).filter(p => p.includes('rask-hooks'))");
            var runtime = await Page.EvaluateAsync<string[]>(
                "() => performance.getEntriesByType('resource').map(e => new URL(e.name).pathname).filter(p => p.endsWith('/rask.wasm.js'))");

            Assert.Equal(["/rask-hooks.js"], requested);
            Assert.Equal(["/rask.wasm.js"], runtime.Distinct());
            Assert.Equal(1, await Page.Locator("script[data-rask-hooks]").CountAsync());
        });

        await StepAsync("Escape dismisses a hovered tooltip and a press keeps it away until the pointer returns", async () =>
        {
            // Before the keyboard steps: a key pressed on the page makes a later focus the keyboard's, and a press would
            // then focus the trigger into showing its tooltip. The one around a button with text: not an icon button,
            // and under the pointer rather than focused.
            await CentreAsync("ui-tooltip-kbd");
            var kbd = Page.Locator("[data-testid='ui-tooltip-kbd'] [data-ui-tooltip]");
            var kbdTrigger = kbd.Locator("button");
            var kbdContent = kbd.Locator("[data-ui-tooltip-content]");
            await kbdTrigger.HoverAsync();
            await Expect(kbdContent).ToBeVisibleAsync();

            // Flux's four: Escape under the pointer, back on the next visit, gone on a press and still gone once
            // the press is released — until the pointer has left and come back.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(kbdContent).ToBeHiddenAsync();
            await Page.Mouse.MoveAsync(2, 2);
            await kbdTrigger.HoverAsync();
            await Expect(kbdContent).ToBeVisibleAsync();
            await Page.Mouse.DownAsync();
            await Expect(kbdContent).ToBeHiddenAsync();
            await Page.Mouse.UpAsync();
            await Page.Mouse.MoveAsync((await kbdTrigger.BoundingBoxAsync())!.X + 4, (await kbdTrigger.BoundingBoxAsync())!.Y + 4);
            await Expect(kbdContent).ToBeHiddenAsync();
            await Page.Mouse.MoveAsync(2, 2);
            await kbdTrigger.HoverAsync();
            await Expect(kbdContent).ToBeVisibleAsync();
            // The pointer off it again for the steps after, which bring their own; a press leaves this one's tooltip
            // to close on its own time, which is not what this step asks about.
            await Page.Mouse.MoveAsync(2, 2);
        });

        await StepAsync("a tooltip shown by keyboard focus stays when the pointer passes over and leaves, and blur takes it away", async () =>
        {
            // A key first, so the focus that follows is the keyboard's (:focus-visible).
            await Page.Keyboard.PressAsync("Shift");
            await trigger.FocusAsync();
            await Expect(content).ToBeVisibleAsync();

            await trigger.HoverAsync();
            await Page.Mouse.MoveAsync(2, 2);

            // A reader who tabbed here and nudged the mouse still needs the label; blur is what takes it away.
            await Expect(content).ToBeVisibleAsync();
            await Page.Keyboard.PressAsync("Tab");
            await Expect(content).ToBeHiddenAsync();
        });

        await StepAsync("a tooltip shows on keyboard focus and Escape dismisses it", async () =>
        {
            await Page.Keyboard.PressAsync("Shift");
            await trigger.FocusAsync();

            await Expect(content).ToBeVisibleAsync();

            await Page.Keyboard.PressAsync("Escape");
            await Expect(content).ToBeHiddenAsync();
            // The focus off the trigger, so the steps after this one start with no tooltip of the keyboard's.
            await trigger.BlurAsync();
        });

        await StepAsync("a tooltip opens on each side it is asked for", async () =>
        {
            await CentreAsync("ui-tooltip-positions");
            var tooltips = Page.Locator("[data-testid='ui-tooltip-positions'] [data-ui-tooltip]");
            const string Offset =
                @"el => { const t = el.firstElementChild.getBoundingClientRect(), c = el.lastElementChild.getBoundingClientRect();
                          return [Math.round(c.left - t.right), Math.round(c.top - t.bottom), Math.round(t.left - c.right), Math.round(t.top - c.bottom)]; }";

            // right · below · left · above: the one that reads 5 is the side it opened on.
            // As on Flux the bubble takes the pointer and may cover the next trigger, so the pointer comes to rest
            // (longer than the 100 ms in which a move is looked at) and moves off before it goes on.
            foreach (var (index, side) in new[] { (0, 3), (1, 0), (2, 1), (3, 2) })
            {
                var bubble = tooltips.Nth(index).Locator("[data-ui-tooltip-content]");
                await tooltips.Nth(index).Locator("button").HoverAsync();
                await Expect(bubble).ToBeVisibleAsync();
                Assert.Equal(5, (await tooltips.Nth(index).EvaluateAsync<int[]>(Offset))[side]);
                await Page.WaitForTimeoutAsync(150);
                await Page.Mouse.MoveAsync(2, 2);
                await Expect(bubble).ToBeHiddenAsync();
            }
        });

        await StepAsync("a toggleable tooltip opens on a click and not on a hover, and Escape closes it", async () =>
        {
            await CentreAsync("ui-tooltip-info");

            // Toggleable: a tap is a click, and a hover is nothing — the only tooltip a phone ever shows.
            var info = Page.Locator("[data-testid='ui-tooltip-info'] [data-ui-tooltip]");
            var panel = info.Locator("[data-ui-tooltip-content]");
            await info.Locator("button").HoverAsync();
            await Expect(panel).ToBeHiddenAsync();
            await info.Locator("button").ClickAsync();
            await Expect(panel).ToBeVisibleAsync();
            await Expect(panel.Locator("p")).ToHaveCountAsync(2);
            await Page.Keyboard.PressAsync("Escape");
            await Expect(panel).ToBeHiddenAsync();
        });

        await StepAsync("a disabled button still explains itself under the pointer, and a shortcut is shown", async () =>
        {
            // A disabled button takes no pointer events, so the hover lands on the wrapper and the tip still shows.
            await CentreAsync("ui-tooltip-disabled");
            var disabled = Page.Locator("[data-testid='ui-tooltip-disabled'] [data-ui-tooltip]");

            await disabled.HoverAsync();

            await Expect(disabled.Locator("[data-ui-tooltip-content]")).ToBeVisibleAsync();
            // The shortcut follows the text, in the tooltip.
            await Expect(Page.Locator("[data-testid='ui-tooltip-kbd'] [data-ui-tooltip-content] span")).ToHaveTextAsync("⌘S");
        });
    });

    // Each example on the open page is on screen with a height of its own.
    private async Task AssertRealSizesAsync(string testids)
    {
        foreach (var id in testids.Split('|'))
        {
            var node = Page.Locator($"[data-testid='{id}']");
            await Expect(node).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            var box = await node.BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.True(box!.Height > 0, $"{id} rendered with zero height.");
        }
    }

    private Task CentreAsync(string testid) =>
        Page.Locator($"[data-testid='{testid}']").EvaluateAsync("el => el.scrollIntoView({ block: 'center' })");
}
