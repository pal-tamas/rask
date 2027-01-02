using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Every component of <c>Rask.Ui</c> a reader can work (<c>EverythingPage</c> in tests/Rask.Ui.Sample), with the socket counted: what only changes
///     what is DRAWN — opening, closing, moving about, turning a page of it — sends the server nothing. A new value is one word, where the component keeps it.
/// </summary>
/// <remarks>
///     Nothing on the page is bound and nothing is listened to, but for the one button and the one menu row of the last step, which
///     show that the count counts. Every step sees what its gesture did first: one that missed would cost nothing either.
/// </remarks>
public sealed class KitAsksNothingTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The components a reader does nothing to, or nothing but what one of the others is for.
    private static readonly Dictionary<string, string> NothingToDo = new(StringComparer.Ordinal)
    {
        ["Alert"] = "words",
        ["AspectRatio"] = "a box",
        ["Attachment"] = "a card of a file; its trigger is a button or a dialog's",
        ["Avatar"] = "an image",
        ["Badge"] = "words",
        ["Breadcrumb"] = "links",
        ["Bubble"] = "words",
        ["ButtonGroup"] = "buttons in a row",
        ["Card"] = "a box",
        ["Empty"] = "words",
        ["Field"] = "a control with its words",
        ["InputGroup"] = "an input with something beside it",
        ["Item"] = "a row of words",
        ["Kbd"] = "words",
        ["Label"] = "words",
        ["Lucide"] = "icons",
        ["Marker"] = "words",
        ["Message"] = "words",
        ["MessageScroller"] = "scrolled as any box",
        ["Pagination"] = "links",
        ["Progress"] = "a bar",
        ["Separator"] = "a line",
        ["Skeleton"] = "a box",
        ["Spinner"] = "an icon",
        ["Table"] = "rows",
        ["Toast"] = "raised by the page, and its own journeys count it (ToastLeavesTypingAloneTests)",
        ["Trace"] = "words",
        ["UiLook"] = "the looks, no component",
    };

    // The components that keep their value on the page where nobody else does: a new one is one word to it.
    private static readonly Dictionary<string, string> Keeps = new(StringComparer.Ordinal)
    {
        ["Calendar"] = "the day picked; turning its months is the browser's",
        ["Combobox"] = "the row picked",
        ["Sidebar"] = "open or shut, which the next page is drawn by",
        ["Slider"] = "where its thumbs stand",
        ["Toggle"] = "pressed or not",
        ["ToggleGroup"] = "which are pressed",
    };

    private static readonly Dictionary<string, Func<IPage, ILocator, Task>> Gestures = new(StringComparer.Ordinal)
    {
        ["Accordion"] = async (page, part) =>
        {
            await part.Locator("[data-slot=accordion-trigger]").First.ClickAsync();
            await Expect(part.GetByText("Thirty days.")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Tab");
            await page.Keyboard.PressAsync("Enter");
            await Expect(part.GetByText("From ten.")).ToBeVisibleAsync();
        },
        ["AlertDialog"] = (page, part) => OpenAndCloseAsync(page, part, "[data-slot=alert-dialog-trigger]", "[data-slot=alert-dialog-content]"),
        ["Button"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Button).HoverAsync();
            await part.GetByRole(AriaRole.Button).FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await Expect(part.GetByRole(AriaRole.Button)).ToBeFocusedAsync();
        },
        ["Calendar"] = async (page, part) =>
        {
            var month = await part.Locator("[data-slot=calendar]").InnerTextAsync();
            await part.GetByRole(AriaRole.Button).Nth(1).ClickAsync();
            await Expect(part.Locator("[data-slot=calendar]")).Not.ToHaveTextAsync(month);
            await part.Locator("td[data-date]:not([data-outside]) button").Nth(9).ClickAsync();
            await Expect(part.Locator("td[aria-selected=true]")).ToHaveCountAsync(1);
            await page.Keyboard.PressAsync("ArrowDown");
        },
        ["Carousel"] = async (_, part) =>
        {
            await Expect(part.Locator("[data-slot=carousel-previous]")).ToBeDisabledAsync();
            await part.Locator("[data-slot=carousel-next]").ClickAsync();
            await Expect(part.Locator("[data-slot=carousel-previous]")).ToBeEnabledAsync();
        },
        ["Chart"] = async (_, part) =>
        {
            await part.Locator("svg").First.HoverAsync();
            await Expect(part.Locator(".recharts-tooltip-wrapper")).ToContainTextAsync("Desktop");
        },
        ["Checkbox"] = async (_, part) =>
        {
            await part.GetByRole(AriaRole.Checkbox).ClickAsync();
            await Expect(part.GetByRole(AriaRole.Checkbox)).ToBeCheckedAsync();
        },
        ["CodeBlock"] = async (_, part) =>
        {
            await part.Locator("[data-slot=code-block-copy-button]").ClickAsync();
            await Expect(part.GetByText("rask new")).ToBeVisibleAsync();
        },
        ["Collapsible"] = async (_, part) =>
        {
            await part.Locator("[data-slot=collapsible-trigger]").ClickAsync();
            await Expect(part.Locator("[data-slot=collapsible-content]")).ToBeVisibleAsync();
        },
        ["Combobox"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Combobox).ClickAsync();
            await page.Keyboard.TypeAsync("po");
            await page.Keyboard.PressAsync("Enter");
            await Expect(part.GetByRole(AriaRole.Combobox)).ToHaveValueAsync("Porto");
        },
        ["Command"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Combobox).ClickAsync();
            await page.Keyboard.TypeAsync("bi");
            await Expect(part.Locator("[role=option]:not([data-hidden])")).ToHaveTextAsync(["Billing"]);
            await page.Keyboard.PressAsync("ArrowDown");
        },
        ["ContextMenu"] = async (page, part) =>
        {
            await part.Locator("[data-slot=context-menu-trigger]").ClickAsync(new() { Button = MouseButton.Right });
            await Expect(part.Locator("[data-slot=context-menu-content]")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("Escape");
            await Expect(part.Locator("[data-slot=context-menu-content]")).ToBeHiddenAsync();
        },
        ["Dialog"] = (page, part) => OpenAndCloseAsync(page, part, "[data-slot=dialog-trigger]", "[data-slot=dialog-content]"),
        ["Drawer"] = (page, part) => OpenAndCloseAsync(page, part, "[data-slot=drawer-trigger]", "[data-slot=drawer-content]"),
        ["DropdownMenu"] = async (page, part) =>
        {
            await part.Locator("[data-slot=dropdown-menu-trigger]").ClickAsync();
            await Expect(part.Locator("[data-slot=dropdown-menu-content]")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowRight");
            await Expect(part.Locator("[data-slot=dropdown-menu-sub-content]")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("ArrowLeft");
            await page.Keyboard.PressAsync("Escape");
            await Expect(part.Locator("[data-slot=dropdown-menu-content]")).ToBeHiddenAsync();
        },
        ["HoverCard"] = async (page, part) =>
        {
            await part.Locator("[data-slot=hover-card-trigger]").HoverAsync();
            await Expect(part.Locator("[data-slot=hover-card-content]")).ToBeVisibleAsync();
            await page.Mouse.MoveAsync(0, 0);
            await Expect(part.Locator("[data-slot=hover-card-content]")).ToBeHiddenAsync();
        },
        ["Input"] = async (_, part) =>
        {
            await part.GetByRole(AriaRole.Textbox).FillAsync("Ada");
            await part.GetByRole(AriaRole.Textbox).BlurAsync();
        },
        ["InputOtp"] = async (page, part) =>
        {
            await part.Locator("input:not([type=hidden])").First.ClickAsync();
            await page.Keyboard.TypeAsync("1234");
            await Expect(part.Locator("input[name=code]")).ToHaveValueAsync("1234");
        },
        ["Menubar"] = async (page, part) =>
        {
            await part.Locator("[data-slot=menubar-trigger]").First.ClickAsync();
            await Expect(part.GetByText("New Tab")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await Expect(part.GetByText("Undo")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(part.GetByText("Undo")).ToBeHiddenAsync();
        },
        ["NativeSelect"] = (_, part) => part.Locator("select").SelectOptionAsync("porto"),
        ["NavigationMenu"] = async (page, part) =>
        {
            await part.Locator("[data-slot=navigation-menu-trigger]").ClickAsync();
            await Expect(part.GetByText("Installation")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(part.GetByText("Installation")).ToBeHiddenAsync();
        },
        ["Popover"] = (page, part) => OpenAndCloseAsync(page, part, "[data-slot=popover-trigger]", "[data-slot=popover-content]"),
        ["Questionnaire"] = async (_, part) =>
        {
            await part.GetByRole(AriaRole.Checkbox).Nth(1).ClickAsync();
            await Expect(part.GetByRole(AriaRole.Checkbox).Nth(1)).ToBeCheckedAsync();
        },
        ["RadioGroup"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Radio).First.ClickAsync();
            await page.Keyboard.PressAsync("ArrowDown");
            await Expect(part.GetByRole(AriaRole.Radio).Nth(1)).ToBeCheckedAsync();
        },
        ["Resizable"] = async (page, part) =>
        {
            var handle = part.Locator("[data-slot=resizable-handle]");
            var before = await handle.GetAttributeAsync("aria-valuenow");
            await handle.FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await Expect(handle).Not.ToHaveAttributeAsync("aria-valuenow", before ?? "none");
        },
        ["ScrollArea"] = async (page, part) =>
        {
            await part.Locator("[data-slot=scroll-area]").HoverAsync();
            await page.Mouse.WheelAsync(0, 100);
            await Expect(part.GetByText("line 0")).Not.ToBeInViewportAsync();
        },
        ["Select"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Combobox).ClickAsync();
            await Expect(part.GetByRole(AriaRole.Option).First).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("End");
            await page.Keyboard.PressAsync("Enter");
            await Expect(part.GetByRole(AriaRole.Combobox)).ToHaveTextAsync("Porto");
        },
        ["Sheet"] = (page, part) => OpenAndCloseAsync(page, part, "[data-slot=sheet-trigger]", "[data-slot=sheet-content]"),
        ["Sidebar"] = async (_, part) =>
        {
            var bar = part.Locator("[data-slot=sidebar][data-state]");
            await Expect(bar).ToHaveAttributeAsync("data-state", "expanded");
            await part.Locator("[data-slot=sidebar-trigger]").ClickAsync();
            await Expect(bar).ToHaveAttributeAsync("data-state", "collapsed");
        },
        ["Slider"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Slider).FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await Expect(part.GetByRole(AriaRole.Slider)).ToHaveValueAsync("31");
        },
        ["Switch"] = async (_, part) =>
        {
            await part.GetByRole(AriaRole.Switch).ClickAsync();
            await Expect(part.GetByRole(AriaRole.Switch)).ToBeCheckedAsync();
        },
        ["Tabs"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Tab).Nth(1).ClickAsync();
            await Expect(part.GetByText("Your email.")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await Expect(part.GetByText("Your plan.")).ToBeVisibleAsync();
        },
        ["Textarea"] = async (_, part) =>
        {
            await part.GetByRole(AriaRole.Textbox).FillAsync("Ada");
            await part.GetByRole(AriaRole.Textbox).BlurAsync();
        },
        ["Toggle"] = async (_, part) =>
        {
            await part.GetByRole(AriaRole.Button).ClickAsync();
            await Expect(part.GetByRole(AriaRole.Button)).ToHaveAttributeAsync("aria-pressed", "true");
        },
        ["ToggleGroup"] = async (_, part) =>
        {
            await part.GetByRole(AriaRole.Button).Nth(1).ClickAsync();
            await Expect(part.GetByRole(AriaRole.Button).Nth(1)).ToHaveAttributeAsync("aria-pressed", "true");
        },
        ["Tooltip"] = async (page, part) =>
        {
            await part.GetByRole(AriaRole.Button).HoverAsync();
            await Expect(part.Locator("[data-slot=tooltip-content]")).ToBeVisibleAsync();
            await page.Mouse.MoveAsync(0, 0);
            await Expect(part.Locator("[data-slot=tooltip-content]")).ToBeHiddenAsync();
        },
    };

    private static async Task OpenAndCloseAsync(IPage page, ILocator part, string trigger, string content)
    {
        await part.Locator(trigger).ClickAsync();
        await Expect(part.Locator(content)).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Escape");
        await Expect(part.Locator(content)).ToBeHiddenAsync();
    }

    [Fact]
    public async Task A_gesture_that_only_changes_what_is_drawn_sends_the_server_nothing()
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(KitAsksNothingTests));
        var page = session.Page;
        await SentFrames.Count(page);
        await PageClock.Install(page);
        Dictionary<string, int> asked = [];

        await session.StepAsync("the page answers a press and its hooks have run", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/everything");
            await page.ClickAsync("#ready");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("heard=1");
            Assert.True(await page.EvaluateAsync<bool>("() => !!document.querySelector('script[data-rask-hooks]') && !window.__raskHookSeam.missed"));
            await page.Clock.RunForAsync(2_000);
        });
        foreach (var (name, gesture) in Gestures)
        {
            await session.StepAsync(name + " is worked", async () =>
            {
                var part = page.Locator($"[data-c={name}]");
                await part.ScrollIntoViewIfNeededAsync();
                await page.Clock.RunForAsync(1_000);
                var before = await SentFrames.SoFarAsync(page);

                await gesture(page, part);
                await page.Clock.RunForAsync(2_000);

                if (await SentFrames.SoFarAsync(page) - before is > 0 and var sent)
                {
                    asked[name] = sent;
                }
            });
        }

        await session.StepAsync("a menu row the page listens to is heard, once", async () =>
        {
            var before = await SentFrames.SoFarAsync(page);
            await page.ClickAsync("#listened [data-slot=dropdown-menu-trigger]");
            await page.ClickAsync("#listened [role=menuitem]");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("heard=2");

            Assert.Equal(1, await SentFrames.SoFarAsync(page) - before);
            Assert.Equal(Keeps.Keys.ToDictionary(static name => name, static _ => 1), asked);
        });
    }

    [Fact]
    public void Every_component_of_the_kit_is_worked_or_has_nothing_to_work()
    {
        var kit = Directory.GetFiles(Path.Combine(Repository.Root, "src", "Rask.Ui", "Generated"), "*.g.cs")
            .Select(file => Path.GetFileName(file)[..^".g.cs".Length]);

        var named = Gestures.Keys.Concat(NothingToDo.Keys);

        Assert.Equal(kit.Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
    }
}
