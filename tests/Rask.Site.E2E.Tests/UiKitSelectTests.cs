using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's select on its page in the UI tab, in a browser: the native select, the listbox's keys and placement,
///     searching in the browser and on the server, several answers, the combobox and its create row. One journey over
///     one load of the page, and the pinned-row example once more on a phone.
/// </summary>
/// <remarks>
///     Every example keeps its own value, so the steps walk the examples in turn; a list left open would lock the page
///     behind it, so a step whose list stays open (several answers, a search that found nothing) shuts it before the next.
///     What the select renders — a list of several saying so, the words of an empty answer — is <c>Rask.Old.Tests</c>'
///     <c>UiSelectSearchTests</c> and <c>UiSelectAskedSearchTests</c>.
/// </remarks>
public sealed class UiKitSelectTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task Every_select_on_its_page_opens_searches_picks_and_creates_from_the_pointer_and_the_keys() => RunAsync(async () =>
    {
        await OpenUiPageAsync("select", "Select");

        await StepAsync("every select example renders with a real size", async () =>
        {
            foreach (var id in new[]
                     {
                         "ui-select", "ui-select-sm", "ui-select-groups", "ui-listbox", "ui-select-button", "ui-select-clearable",
                         "ui-select-prefix", "ui-select-icons", "ui-select-descriptions", "ui-select-avatars", "ui-select-content",
                         "ui-select-width", "ui-select-search", "ui-select-long", "ui-select-search-slot", "ui-select-keywords", "ui-multiselect",
                         "ui-select-suffix", "ui-select-checkbox", "ui-select-clear", "ui-combobox", "ui-select-input", "ui-select-backend",
                         "ui-select-store", "ui-select-server", "ui-select-server-many", "ui-select-choices", "ui-select-source", "ui-select-leading", "ui-select-create", "ui-select-create-search", "ui-select-loading",
                         "ui-select-validation", "ui-select-modal",
                     })
            {
                var node = Page.Locator($"[data-testid='{id}']");
                await Expect(node).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

                var box = await node.BoundingBoxAsync();
                Assert.NotNull(box);
                Assert.True(box!.Height > 0, $"{id} rendered with zero height.");
            }
        });

        await StepAsync("the native select reports its pick", async () =>
        {
            await Page.Locator("#ui-select-native").SelectOptionAsync("Accounting");

            await Expect(Page.Locator("[data-testid='ui-select-state']")).ToHaveTextAsync("Chosen: Accounting.");
        });

        await StepAsync("a select given rows lists them in the reader's alphabet and clears a member that may hold nothing", async () =>
        {
            var button = Page.Locator("#ui-select-choices");
            var state = Page.Locator("[data-testid='ui-select-choices-state']");

            await Expect(button).ToContainTextAsync("Choose...");
            await button.ClickAsync();
            var rows = Page.Locator("[data-ui-select]", new PageLocatorOptions { Has = button }).Locator("[data-ui-option]:visible");
            await Expect(rows).ToHaveCountAsync(5);
            await Expect(rows).ToContainTextAsync(["Ábel Transport", "Alpine Freight", "Bergmann Logistik", "Danube Express", "Zenith Express"]);
            await rows.Nth(2).ClickAsync();
            await Expect(state).ToContainTextAsync("Company: 2.");
            await Expect(button).ToContainTextAsync("Bergmann Logistik");

            await Page.Locator("[data-ui-select]", new PageLocatorOptions { Has = button }).Locator("[aria-label='Clear selected']").ClickAsync();

            await Expect(state).ToContainTextAsync("Company: none.");
        });

        // Before the next step: the name of the held row is only the button's until something else is picked.
        await StepAsync("a select given a search names its held row and picks from the answer", async () =>
        {
            var button = Page.Locator("#ui-select-choices-search");
            var list = Page.Locator("[data-ui-select]", new PageLocatorOptions { Has = button });
            var field = list.Locator("[data-ui-select-search] input");

            await Expect(button).ToContainTextAsync("Bergmann Logistik");
            await button.ClickAsync();
            await field.FillAsync("berl");
            // The whole answer, not rows within it: the first twenty drawn on opening hold both names already, and a press
            // aimed while the answer shrinks the list to two lands outside it, on the locked page, and closes it.
            await Expect(list.Locator("[data-ui-option]:visible")).ToHaveTextAsync(["Bergmann Logistik", "Berlin Cargo"]);
            await list.Locator("[data-ui-option]:visible", new LocatorLocatorOptions { HasTextString = "Berlin Cargo" }).ClickAsync();

            await Expect(Page.Locator("[data-testid='ui-select-choices-state']")).ToContainTextAsync("Driver: 5.");
            await Expect(button).ToContainTextAsync("Berlin Cargo");
        });

        // The press lands in the timer task right after the one that sends what was typed (both wait the pause, and the
        // browser runs them in the order they were set), so it is read from the list as drawn and reaches the page after
        // the answer has moved its row. Delta Couriers, tenth of the twenty drawn on opening, is second of the answer (after
        // Berlin Cargo, the row the step before picked), and is not what the select already holds.
        await StepAsync("a row pressed as the search answers is the row picked", async () =>
        {
            var button = Page.Locator("#ui-select-choices-search");
            var list = Page.Locator("[data-ui-select]", new PageLocatorOptions { Has = button });
            await button.ClickAsync();
            await Expect(list.Locator("[data-ui-option]:visible", new LocatorLocatorOptions { HasTextString = "Delta Couriers" })).ToBeVisibleAsync();

            await Page.EvaluateAsync("""
                () => {
                    const list = document.querySelector('#ui-select-choices-search').closest('[data-ui-select]');
                    const field = list.querySelector('[data-ui-select-search] input');
                    const row = [...list.querySelectorAll('[data-ui-option]')].find(r => r.textContent.includes('Delta Couriers'));
                    field.value = 'delt';
                    field.dispatchEvent(new InputEvent('input', { bubbles: true }));
                    setTimeout(() => row.click(), Number(field.getAttribute('data-rask-debounce')));
                }
                """);

            await Expect(Page.Locator("[data-testid='ui-select-choices-state']")).ToContainTextAsync("Driver: 10.");
            await Expect(button).ToContainTextAsync("Delta Couriers");
        });

        await StepAsync("a select over a read face names a row on no page reached and picks from a search", async () =>
        {
            var button = Page.Locator("#ui-select-source");
            var list = Page.Locator("[data-ui-select]", new PageLocatorOptions { Has = button });
            var rows = list.Locator("[data-ui-option]:visible");
            await Expect(button).ToContainTextAsync("Company 437");
            await button.ScrollIntoViewIfNeededAsync();
            await button.ClickAsync();
            await Expect(rows.First).ToHaveTextAsync("Company 437");

            await list.Locator("[data-ui-select-search] input").FillAsync("012");

            await Expect(rows).ToHaveTextAsync(["Company 437", "Company 012"]);
            await rows.Nth(1).ClickAsync();
            await Expect(Page.Locator("[data-testid='ui-select-source-state']")).ToContainTextAsync("Company: 12.");
            await Expect(button).ToContainTextAsync("Company 012");
        });

        await StepAsync("on a desktop a leading row stands first and stays while a search narrows the rest", LeadingRowAsync);

        // The listbox's three steps start with the walk that picks, as the cursor's first row is the first only before
        // anything was chosen; the steps after it do not care what is.
        await StepAsync("the listbox opens, walks and picks from the keyboard", async () =>
        {
            var box = Page.Locator("#ui-select-listbox");
            var list = Page.Locator("[data-testid='ui-listbox'] [role='listbox']").First;

            // An arrow opens it, as on Flux; focus stays on the button and aria-activedescendant names the row.
            await box.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowDown");
            await Expect(list).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Expect(box).ToHaveAttributeAsync("aria-expanded", "true");
            await Page.Keyboard.PressAsync("ArrowDown");
            var active = await box.GetAttributeAsync("aria-activedescendant");
            await Page.Keyboard.PressAsync("Enter");

            Assert.False(string.IsNullOrEmpty(active), "the cursor did not move");
            await Expect(Page.Locator("[data-testid='ui-listbox-state']")).ToHaveTextAsync("Chosen: Design services.");
            await Expect(list).ToBeHiddenAsync();
            await Expect(box).ToBeFocusedAsync();
        });

        await StepAsync("Enter leaves a closed listbox shut and an open one locks the page behind it", async () =>
        {
            var box = Page.Locator("#ui-select-listbox");

            // Flux's button is not a native one: Enter does not press it. An arrow opens it without scrolling the page.
            await box.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(box).ToHaveAttributeAsync("aria-expanded", "false");
            var before = (await box.BoundingBoxAsync())!.Y;
            await Page.Keyboard.PressAsync("ArrowDown");
            await Expect(box).ToHaveAttributeAsync("aria-expanded", "true");

            Assert.Equal(before, (await box.BoundingBoxAsync())!.Y);
            Assert.Equal("hidden", await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflowY"));
            Assert.Equal("none", await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).pointerEvents"));
            await Page.Keyboard.PressAsync("Escape");
            await Expect(box).ToHaveAttributeAsync("aria-expanded", "false");
            Assert.Equal("visible", await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflowY"));
        });

        await StepAsync("the open list hangs under its button as wide as it is, and Escape shuts it with the focus on its button", async () =>
        {
            var box = Page.Locator("#ui-select-listbox");
            var list = Page.Locator("[data-testid='ui-listbox'] [data-ui-options]").First;

            await box.ClickAsync();
            await Expect(list).ToBeVisibleAsync();
            await Expect(box).ToHaveAttributeAsync("aria-expanded", "true");
            var button = await box.BoundingBoxAsync();
            var popup = await list.BoundingBoxAsync();

            // Flux's gap is five pixels; the list lines up with the button's start and takes its width.
            Assert.Equal(button!.X, popup!.X, 1);
            Assert.Equal(button.Width, popup.Width, 1);
            Assert.Equal(button.Y + button.Height + 5, popup.Y, 1);

            await Page.Keyboard.PressAsync("Escape");

            await Expect(box).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(box).ToBeFocusedAsync();
        });

        await StepAsync("the searchable listbox takes the keys and filters as it is typed into", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-select-search']");

            await Page.Locator("#ui-select-searchable").ClickAsync();
            await Expect(scope.Locator("[data-ui-select-search] input").First).ToBeFocusedAsync();
            await Page.Keyboard.TypeAsync("leg");
            await Expect(scope.Locator("[data-ui-option]:visible")).ToHaveCountAsync(1);
            await Page.Keyboard.PressAsync("Enter");

            await Expect(Page.Locator("[data-testid='ui-select-search-state']")).ToHaveTextAsync("Chosen: Legal services.");
            await Expect(Page.Locator("#ui-select-searchable")).ToBeFocusedAsync();
        });

        await StepAsync("a search that waits for a pause asks the store once and picks from its answer", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-select-store']");

            await Page.Locator("#ui-select-store").ClickAsync();
            await Expect(scope.Locator("[data-ui-select-search] input")).ToBeFocusedAsync();
            // One `input` for the whole word: how fast a loaded runner types is not what the pause is held to here.
            await scope.Locator("[data-ui-select-search] input").FillAsync("ber");
            await Expect(scope.Locator("[data-ui-option]:visible")).ToHaveTextAsync(["Berlin", "Bern"]);
            await scope.Locator("[data-ui-option]", new LocatorLocatorOptions { HasTextString = "Bern" }).ClickAsync();

            // One query for the word, and one for the empty field the pick left behind it: the page's search follows the field.
            await Expect(Page.Locator("[data-testid='ui-select-store-state']")).ToHaveTextAsync("City: Bern. Queries: 2.");
            await Expect(Page.Locator("#ui-select-store")).ToContainTextAsync("Bern");
        });

        await StepAsync("a select that asks the page says it is loading, keeps its answer and picks from the keyboard", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-select-server']");
            var button = Page.Locator("#ui-select-server");
            var field = scope.Locator("[data-ui-select-search] input");

            // Named before anything is found, by the option written as a child; the first twenty are there on opening.
            await Expect(button).ToContainTextAsync("Bergmann Logistik");
            await button.ClickAsync();
            await Expect(field).ToBeFocusedAsync();
            await Expect(scope.Locator("[data-ui-option]")).ToHaveCountAsync(20);

            // While the slow store answers, the field waits and the rows drawn stay, as on Flux.
            await WatchTheWaitAsync(field);
            await field.FillAsync("berl");
            var berl = await TheWaitAsync(field);
            Assert.Equal(20, berl.Rows);
            // The partner the value holds stays first, whatever the search found.
            await Expect(scope.Locator("[data-ui-option]")).ToHaveTextAsync(["Bergmann Logistik", "Berlin Cargo"]);
            // Typing lit the first row, as on Flux; the arrow goes on to the next and Enter picks it.
            await field.PressAsync("ArrowDown");
            await field.PressAsync("Enter");

            await Expect(Page.Locator("[data-testid='ui-select-server-state']")).ToContainTextAsync("Partner: 5.");
            await Expect(button).ToContainTextAsync("Berlin Cargo");

            await button.ClickAsync();
            await field.FillAsync("zzz");
            var empty = scope.Locator("[data-ui-listbox-empty]");
            await Expect(empty).ToBeVisibleAsync();

            // With no row to show, the empty row says Flux's `when-loading` words while the next answer is on its way: drawn
            // over its own words, which take no room meanwhile.
            await WatchTheWaitAsync(field);
            await field.PressSequentiallyAsync("q");
            var zzzq = await TheWaitAsync(field);
            Assert.Equal("\"Loading...\"", zzzq.Before);
            Assert.Equal("0px", zzzq.FontSize);
            Assert.Equal("none", await empty.EvaluateAsync<string>("el => getComputedStyle(el, '::before').content"));
            await Expect(empty).ToBeVisibleAsync();
            await CloseAsync(button);
        });

        await StepAsync("a multi-select that asks the page keeps every answer in its list", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-select-server-many']");
            var button = Page.Locator("#ui-select-server-many");

            await button.ClickAsync();
            await scope.Locator("[data-ui-option]", new LocatorLocatorOptions { HasTextString = "Alpine Freight" }).ClickAsync();
            await scope.Locator("[data-ui-option]", new LocatorLocatorOptions { HasTextString = "Atlas Haulage" }).ClickAsync();
            await scope.Locator("[data-ui-select-search] input").FillAsync("zen");

            await Expect(scope.Locator("[data-ui-option]")).ToHaveTextAsync(["Alpine Freight", "Atlas Haulage", "Zenith Express"]);
            await Expect(button).ToContainTextAsync("2 selected");
            await Expect(Page.Locator("[data-testid='ui-select-server-many-state']")).ToHaveTextAsync("Partners: 1, 2.");
            await CloseAsync(button);
        });

        await StepAsync("a combobox that waits for a pause asks the store once and picks from its answer", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-select-backend']");
            var input = Page.Locator("#ui-select-backend");

            await input.ClickAsync();
            await Expect(scope.Locator("[data-ui-option]:visible")).ToHaveCountAsync(6);
            // One `input` for the whole word: how fast a loaded runner types is not what the pause is held to here.
            await input.FillAsync("an");
            await Expect(scope.Locator("[data-ui-option]:visible")).ToHaveTextAsync(["Branding", "Analytics", "Performance"]);
            await scope.Locator("[data-ui-option]:visible", new LocatorLocatorOptions { HasTextString = "Analytics" }).ClickAsync();

            // The search for "an", then the words the input went on to say: the page's search follows the input.
            await Expect(Page.Locator("[data-testid='ui-select-backend-state']")).ToHaveTextAsync("Project: Analytics. Searches: 2.");
            await Expect(input).ToHaveValueAsync("Analytics");
            await Expect(input).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await StepAsync("the multiple listbox stays open and counts its answers", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-multiselect']");
            var box = Page.Locator("#ui-select-multiple");

            await box.ClickAsync();
            await scope.Locator("[data-ui-option]", new LocatorLocatorOptions { HasTextString = "Design services" }).ClickAsync();
            await scope.Locator("[data-ui-option]", new LocatorLocatorOptions { HasTextString = "Other" }).ClickAsync();

            await Expect(scope.Locator("[role='listbox']")).ToBeVisibleAsync();
            await Expect(box).ToContainTextAsync("2 selected");
            await Expect(Page.Locator("[data-testid='ui-multiselect-state']")).ToContainTextAsync("Design services, Other");
            await CloseAsync(box);
        });

        await StepAsync("the checkbox listbox ticks the box of every answer", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-select-checkbox']");
            var box = Page.Locator("#ui-select-checkbox");

            await box.ClickAsync();
            await scope.Locator("[data-ui-option]", new LocatorLocatorOptions { HasTextString = "Photography" }).ClickAsync();
            await scope.Locator("[data-ui-option]", new LocatorLocatorOptions { HasTextString = "Legal services" }).ClickAsync();

            var ticked = scope.Locator("[data-ui-option][data-selected]");
            await Expect(ticked).ToHaveCountAsync(2);
            await Expect(ticked.Nth(0).Locator("svg")).ToBeVisibleAsync();
            await Expect(ticked.Nth(1).Locator("svg")).ToBeVisibleAsync();
            await Expect(scope.Locator("[data-ui-option]:not([data-selected]) svg").First).ToBeHiddenAsync();
            await Expect(Page.Locator("[data-testid='ui-select-checkbox-state']")).ToContainTextAsync("Photography, Legal services");
            await CloseAsync(box);
        });

        await StepAsync("the combobox filters and shows its answer", async () =>
        {
            var input = Page.Locator("#ui-select-combobox");

            await input.ClickAsync();
            await Page.Keyboard.TypeAsync("de");
            await Expect(Page.Locator("[data-testid='ui-combobox'] [data-ui-option]:visible")).ToHaveCountAsync(2);
            await Page.Keyboard.PressAsync("ArrowDown");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(input).ToHaveValueAsync("Web development");
            await Expect(Page.Locator("[data-testid='ui-combobox-state']")).ToHaveTextAsync("Industry: Web development.");
            await Expect(input).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await StepAsync("the combobox creates the option that is not there", async () =>
        {
            var input = Page.Locator("#ui-select-create");

            await input.ClickAsync();
            await Page.Keyboard.TypeAsync("Onboarding");
            await Expect(Page.Locator("[data-testid='ui-select-create'] [data-ui-option-create]:visible")).ToHaveCountAsync(1);
            await Page.Keyboard.PressAsync("Enter");

            await Expect(Page.Locator("[data-testid='ui-select-create-state']")).ToHaveTextAsync("Project: Onboarding.");
            await Expect(input).ToHaveAttributeAsync("aria-expanded", "false");
        });

        // Flux's create row with a backend search, measured on fluxui.dev (2026-11-10): out of reach while a search is on its
        // way, so no option is made of a search about to change, and spinning once pressed until the option is made. The
        // example's store and its create both take 600 ms. What the row says is caught as it is written, by an observer of
        // its own (as `WatchTheWaitAsync` does), never by sampling a window a slow runner can step over.
        await StepAsync("a create row waits for the search and spins until its option is made", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-select-create-search']");
            var input = scope.Locator("input[role='combobox']");
            var create = scope.Locator("[data-ui-option-create]");
            var anything = new System.Text.RegularExpressions.Regex(".*");
            await input.ScrollIntoViewIfNeededAsync();
            await input.ClickAsync();
            await input.PressSequentiallyAsync("Onboarding");
            await Expect(create).ToBeVisibleAsync();
            await Expect(input).Not.ToHaveAttributeAsync("data-loading", anything);
            await create.EvaluateAsync(
                """
                row => {
                    const field = row.closest('[data-ui-select]').querySelector('input[role=combobox]');
                    const popup = row.closest('[popover]');
                    window.__raskCreate = [];
                    new MutationObserver(() => window.__raskCreate.push({
                        searching: field.hasAttribute('data-loading'),
                        off: row.getAttribute('aria-disabled'),
                        spins: row.hasAttribute('data-loading'),
                        busy: row.getAttribute('aria-busy'),
                        open: popup.matches(':popover-open'),
                    })).observe(row, { attributes: true, attributeFilter: ['aria-disabled', 'data-loading', 'aria-busy'] });
                }
                """);

            // One more letter: the search goes out, and the row is off the moment it does, until the answer.
            await input.PressSequentiallyAsync("s");
            await Page.WaitForFunctionAsync("() => window.__raskCreate.some(s => s.off === 'true')");
            await Expect(input).Not.ToHaveAttributeAsync("data-loading", anything);
            await Expect(create).Not.ToHaveAttributeAsync("aria-disabled", anything);
            await create.ClickAsync();

            await Expect(scope.Locator("[data-testid='ui-select-create-search-state']")).ToHaveTextAsync("Project: Onboardings.");
            await Expect(scope.Locator("[popover]")).Not.ToBeVisibleAsync();
            Assert.Null(await input.GetAttributeAsync("aria-busy"));
            var seen = await Page.EvaluateAsync<System.Text.Json.JsonElement>("() => window.__raskCreate");
            var states = seen.EnumerateArray().ToList();
            Assert.Contains(states, s => s.GetProperty("searching").GetBoolean() && s.GetProperty("off").GetString() == "true");
            Assert.DoesNotContain(states, s => s.GetProperty("searching").GetBoolean() && s.GetProperty("off").ValueKind == System.Text.Json.JsonValueKind.Null);
            Assert.Contains(states, s => s.GetProperty("spins").GetBoolean() && s.GetProperty("busy").GetString() == "true" && s.GetProperty("open").GetBoolean());
        });

        // A phone's own context — touch and a phone's viewport — so a page of its own, loaded there.
        await StepAsync("on a phone a leading row stands first and stays while a search narrows the rest", () => OnAPhoneAsync(async () =>
        {
            await OpenUiPageAsync("select", "Select");
            await LeadingRowAsync();
        }));
    });

    // The "Rows pinned first" example: "No company" above the sorted companies, kept while typing hides the others, and
    // picked like any row.
    private async Task LeadingRowAsync()
    {
        var button = Page.Locator("#ui-select-leading");
        var list = Page.Locator("[data-ui-select]", new PageLocatorOptions { Has = button });
        var rows = list.Locator("[data-ui-option]:visible");
        await button.ScrollIntoViewIfNeededAsync();
        await button.ClickAsync();
        await Expect(rows).ToHaveTextAsync(["No company", "Ábel Transport", "Alpine Freight", "Bergmann Logistik", "Zenith Express"]);

        await list.Locator("[data-ui-select-search] input").FillAsync("berg");

        await Expect(rows).ToHaveTextAsync(["No company", "Bergmann Logistik"]);
        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - innerWidth");
        Assert.True(overflow <= 0, $"the page scrolls {overflow}px sideways");
        await rows.First.ClickAsync();
        await Expect(Page.Locator("[data-testid='ui-select-leading-state']")).ToContainTextAsync("Company: 0.");
        await Expect(button).ToContainTextAsync("No company");
    }

    // Shuts an open list from the keyboard, as a reader does, so the page behind it is not locked for the next step.
    private async Task CloseAsync(ILocator trigger)
    {
        await Page.Keyboard.PressAsync("Escape");
        await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");
    }

    // The select as it was the moment the runtime marked its field waiting (`data-loading`).
    private sealed record Waiting(int Rows, string? Before, string? FontSize);

    // Records the select the moment its search field is marked waiting. The mark lasts from the moment the question leaves
    // until the answer — a window an assertion that polls can step over on a slow runner — so it is caught when it is
    // written, by the field's own MutationObserver, never by sampling.
    private static Task WatchTheWaitAsync(ILocator field) => field.EvaluateAsync(
        """
        el => {
            window.__raskWait = null;
            const watch = new MutationObserver(() => {
                if (!el.hasAttribute('data-loading') || window.__raskWait) return;
                const root = el.closest('[data-ui-select]');
                const empty = root.querySelector('[data-ui-listbox-empty]');
                window.__raskWait = {
                    rows: root.querySelectorAll('[data-ui-option]').length,
                    before: empty ? getComputedStyle(empty, '::before').content : null,
                    fontSize: empty ? getComputedStyle(empty).fontSize : null,
                };
                watch.disconnect();
            });
            watch.observe(el, { attributes: true, attributeFilter: ['data-loading'] });
        }
        """);

    // Waits for the mark to be written and then taken off with the answer, and hands back the select as it was marked.
    private async Task<Waiting> TheWaitAsync(ILocator field)
    {
        await Page.WaitForFunctionAsync("() => window.__raskWait !== null");
        await Expect(field).Not.ToHaveAttributeAsync("data-loading", new System.Text.RegularExpressions.Regex(".*"));
        var seen = await Page.EvaluateAsync<System.Text.Json.JsonElement>("() => window.__raskWait");

        return new Waiting(
            seen.GetProperty("rows").GetInt32(),
            seen.GetProperty("before").GetString(),
            seen.GetProperty("fontSize").GetString());
    }
}
