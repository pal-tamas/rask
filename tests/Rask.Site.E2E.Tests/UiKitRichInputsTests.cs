using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The composer, autocomplete, pillbox and file upload on their pages in the UI tab, in a browser: what the runtime
///     and the browser do in place of Flux's script, which no markup assertion can see. One journey per page, each over
///     one load of it.
/// </summary>
/// <remarks>
///     What an upload renders — a disabled one's disabled input among it — is <c>Rask.Ui.Tests</c>'
///     <c>UiFileUploadTests</c>.
/// </remarks>
public sealed class UiKitRichInputsTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // A 1 × 1 PNG.
    private const string OnePixelPng =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_composer_grows_with_its_lines_and_sends_on_its_own_key() => RunAsync(async () =>
    {
        await OpenUiPageAsync("composer", "Composer");

        await StepAsync("every example on the page renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-composer|ui-composer-header|ui-composer-inline|ui-composer-input|ui-composer-height|ui-composer-enter|ui-composer-rich|ui-composer-disabled|ui-composer-invalid"));

        await StepAsync("a composer grows as lines are typed and sends its form on Ctrl+Enter", async () =>
        {
            var prompt = Page.Locator("#ui-composer-prompt");
            await prompt.FocusAsync();
            var before = (await prompt.BoundingBoxAsync())!.Height;
            await Page.Keyboard.TypeAsync("What is Rask?");
            await Page.Keyboard.PressAsync("Enter");
            await Page.Keyboard.PressAsync("Enter");
            await Page.Keyboard.TypeAsync("Briefly.");

            await Page.Keyboard.PressAsync("Control+Enter");

            await Expect(Page.Locator("[data-testid='ui-composer-sent']")).ToContainTextAsync("Sent: What is Rask?");
            Assert.True((await prompt.BoundingBoxAsync())!.Height > before, "the composer did not grow with its third line.");
        });

        await StepAsync("a composer that sends on Enter keeps Shift+Enter for a new line", async () =>
        {
            await Page.Locator("#ui-composer-enter").FocusAsync();
            await Page.Keyboard.TypeAsync("One");
            await Page.Keyboard.PressAsync("Shift+Enter");
            await Page.Keyboard.TypeAsync("Two");

            await Page.Keyboard.PressAsync("Enter");

            await Expect(Page.Locator("[data-testid='ui-composer-enter-sent']")).ToContainTextAsync("Sent: One Two");
        });
    });

    [Fact]
    public Task An_autocomplete_filters_takes_a_pick_keeps_free_text_and_asks_its_store_after_a_pause() => RunAsync(async () =>
    {
        await OpenUiPageAsync("autocomplete", "Autocomplete");
        var input = Page.Locator("#ui-autocomplete-state");
        var state = Page.Locator("[data-testid='ui-autocomplete-value']");

        await StepAsync("every example on the page renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-autocomplete|ui-autocomplete-search"));

        await StepAsync("the autocomplete filters as it is typed into and writes the pick into itself", async () =>
        {
            await input.ClickAsync();
            await Page.Keyboard.TypeAsync("ne");
            await Expect(Page.Locator("[data-testid='ui-autocomplete'] [data-ui-autocomplete-item]:visible")).ToHaveCountAsync(10);
            await Page.Keyboard.PressAsync("ArrowDown");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(input).ToHaveValueAsync("Maine");
            await Expect(input).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(state).ToContainTextAsync("State: Maine.");
        });

        await StepAsync("Escape empties the autocomplete and text that is no item stays when it is left", async () =>
        {
            // Emptied first: after the pick the step before left in it, "Tex" would match nothing.
            await input.ClickAsync();
            await input.FillAsync(string.Empty);
            await Page.Keyboard.TypeAsync("Tex");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(input).ToHaveValueAsync("");
            await Page.Keyboard.TypeAsync("Atlantis");
            await Page.Keyboard.PressAsync("Tab");

            await Expect(input).ToHaveValueAsync("Atlantis");
            await Expect(state).ToContainTextAsync("State: Atlantis.");
        });

        await StepAsync("text typed straight after Escape is all the autocomplete holds", async () =>
        {
            await input.ClickAsync();
            await input.FillAsync(string.Empty);
            await Page.Keyboard.TypeAsync("Tex");
            // No wait for the emptied input between the two: the keys after Escape must not land in what it cleared.
            await Page.Keyboard.PressAsync("Escape");
            await Page.Keyboard.TypeAsync("Narnia");
            await Page.Keyboard.PressAsync("Tab");

            await Expect(input).ToHaveValueAsync("Narnia");
            await Expect(state).ToContainTextAsync("State: Narnia.");
            await Expect(input).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await StepAsync("an autocomplete that waits for a pause asks the store once and takes the item pressed", async () =>
        {
            var city = Page.Locator("#ui-autocomplete-city");
            var said = Page.Locator("[data-testid='ui-autocomplete-city-state']");

            await city.ClickAsync();
            await city.FillAsync("ber");
            await Expect(said).ToHaveTextAsync("City: ber. Searches: 1.");
            await Page.Locator("[data-testid='ui-autocomplete-search'] [data-ui-autocomplete-item]:visible", new PageLocatorOptions { HasTextString = "Bern" }).ClickAsync();

            await Expect(said).ToHaveTextAsync("City: Bern. Searches: 2.");
            await Expect(city).ToHaveValueAsync("Bern");
        });
    });

    [Fact]
    public Task A_pillbox_pills_its_picks_from_a_list_a_search_a_store_or_typing_and_creates_a_missing_tag() => RunAsync(async () =>
    {
        await OpenUiPageAsync("pillbox", "Pillbox");
        var tags = Page.Locator("#ui-pillbox-tags");

        await StepAsync("every example on the page renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-pillbox|ui-pillbox-sm|ui-pillbox-searchable|ui-pillbox-icons|ui-pillbox-combobox|ui-pillbox-create|ui-pillbox-backend|ui-pillbox-store|ui-pillbox-choices|ui-pillbox-paged|ui-pillbox-loading|ui-pillbox-validation|ui-pillbox-modal"));

        await StepAsync("the pillbox shows each pick as a pill and takes it off again", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-pillbox']");
            var pills = tags.Locator("[data-value]");

            await tags.ClickAsync();
            await scope.Locator("[data-ui-listbox-option]:visible", new LocatorLocatorOptions { HasTextString = "Sales" }).ClickAsync();
            await scope.Locator("[data-ui-listbox-option]:visible", new LocatorLocatorOptions { HasTextString = "Design" }).ClickAsync();
            await Expect(pills).ToHaveTextAsync(["Sales", "Design"]);
            await Expect(Page.Locator("[data-testid='ui-pillbox-state']")).ToContainTextAsync("Tags: Sales, Design.");
            await Page.Keyboard.PressAsync("Escape");
            await pills.First.Locator("> div").Last.ClickAsync();

            await Expect(pills).ToHaveTextAsync(["Design"]);
            await Expect(tags).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await StepAsync("the pillbox opens from the keyboard without the page moving behind it", async () =>
        {
            // The trigger is no button: Space and the arrows open it in C#, and the runtime keeps them from the page.
            await tags.FocusAsync();
            var before = (await tags.BoundingBoxAsync())!.Y;
            await Page.Keyboard.PressAsync("Space");
            await Expect(tags).ToHaveAttributeAsync("aria-expanded", "true");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(tags).ToHaveAttributeAsync("aria-expanded", "false");
            await Page.Keyboard.PressAsync("ArrowDown");
            await Expect(tags).ToHaveAttributeAsync("aria-expanded", "true");

            Assert.Equal(before, (await tags.BoundingBoxAsync())!.Y);
            // Closed again for the steps after it.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(tags).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await StepAsync("the searchable pillbox filters from its search field", async () =>
        {
            // The pillbox itself: the section holds a second one with a search field, over a store.
            var scope = Page.Locator("[data-ui-pillbox]:has(#ui-pillbox-searchable)");
            var search = scope.Locator("[data-ui-pillbox-search] input");

            await Page.Locator("#ui-pillbox-searchable").ClickAsync();
            await Expect(search).ToBeFocusedAsync();
            await Expect(search).ToHaveAttributeAsync("placeholder", "Filter skills...");
            await Page.Keyboard.TypeAsync("p");
            await Expect(scope.Locator("[data-ui-options] [data-ui-listbox-option]:visible")).ToHaveCountAsync(4);
            await Page.Keyboard.PressAsync("ArrowDown");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(search).ToHaveValueAsync("");
            await Expect(Page.Locator("[data-testid='ui-pillbox-searchable-state']")).ToContainTextAsync("Skills: TypeScript.");
            await Page.Keyboard.PressAsync("Escape");
        });

        await StepAsync("a pillbox search that waits for a pause asks the store once and adds a pill from its answer", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-pillbox-store']");

            await Page.Locator("#ui-pillbox-store").ClickAsync();
            var field = Page.Locator("#ui-pillbox-store").Locator("xpath=..").Locator("[data-ui-pillbox-search] input");
            await Expect(field).ToBeFocusedAsync();
            await field.FillAsync("script");
            await Expect(scope.Locator("[data-ui-listbox-option]:visible")).ToHaveTextAsync(["JavaScript", "TypeScript"]);
            await scope.Locator("[data-ui-listbox-option]:visible", new LocatorLocatorOptions { HasTextString = "TypeScript" }).ClickAsync();

            // The search for "script", and the empty one the pick left behind it.
            await Expect(Page.Locator("[data-testid='ui-pillbox-store-state']")).ToContainTextAsync("Skills: TypeScript. Searches: 2.");
            await Expect(field).ToHaveValueAsync(string.Empty);
            await Page.Keyboard.PressAsync("Escape");
        });

        await StepAsync("a pillbox given rows lists them in the reader's alphabet and pills the words alone", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-pillbox-choices']");

            await Expect(scope).ToContainTextAsync("Choose...");
            await Page.Locator("#ui-pillbox-choices").ClickAsync();
            var rows = scope.Locator("[data-ui-listbox-option]:visible");
            await Expect(rows).ToContainTextAsync(["ÁBC-123", "ABD-456", "CSE-321", "XYZ-789"]);
            await Expect(rows.First).ToContainTextAsync("Volvo FH16");
            await rows.Nth(1).ClickAsync();

            await Expect(Page.Locator("[data-testid='ui-pillbox-choices-state']")).ToHaveTextAsync("Vehicles: 2.");
            await Expect(scope.Locator("[data-ui-pillbox-trigger]")).ToContainTextAsync("ABD-456");
            await Expect(scope.Locator("[data-ui-pillbox-trigger]")).Not.ToContainTextAsync("MAN TGX");
            await Page.Keyboard.PressAsync("Escape");
        });

        await StepAsync("the combobox pillbox is typed into among its pills", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-pillbox-combobox']");
            var input = Page.Locator("#ui-pillbox-combobox");
            var state = Page.Locator("[data-testid='ui-pillbox-combobox-state']");

            await input.ClickAsync();
            await Page.Keyboard.TypeAsync("ru");
            await Expect(scope.Locator("[data-ui-listbox-option]:visible")).ToHaveCountAsync(2);
            await Page.Keyboard.PressAsync("Enter");
            await Expect(input).ToHaveValueAsync("");
            await Expect(state).ToContainTextAsync("Skills: Ruby.");
            await Page.Keyboard.PressAsync("Backspace");

            await Expect(state).ToContainTextAsync("Skills: none.");
            await Page.Keyboard.PressAsync("Escape");
        });

        await StepAsync("the pillbox creates the tag that is not there", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-pillbox-create']");
            var input = Page.Locator("#ui-pillbox-create");

            await input.ClickAsync();
            await Page.Keyboard.TypeAsync("Research");
            await Expect(scope.Locator("[data-ui-option-create]:visible")).ToContainTextAsync("Create new \"Research\"");
            await scope.Locator("[data-ui-option-create]:visible").ClickAsync();

            await Expect(input).ToHaveValueAsync("");
            await Expect(Page.Locator("[data-testid='ui-pillbox-create-state']")).ToContainTextAsync("Tags: Research.");
            await Page.Keyboard.PressAsync("Escape");
        });

        await StepAsync("a pillbox input that waits for a pause asks the store once and keeps its pills under the next search", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-pillbox-backend']");
            var state = Page.Locator("[data-testid='ui-pillbox-backend-state']");
            var input = Page.Locator("#ui-pillbox-backend");
            var trigger = Page.Locator("[data-ui-pillbox-trigger]:has(#ui-pillbox-backend)");

            await input.ClickAsync();
            await input.FillAsync("des");
            await Expect(scope.Locator("[data-ui-listbox-option]:visible")).ToHaveTextAsync(["Design"]);
            await scope.Locator("[data-ui-listbox-option]:visible").ClickAsync();
            await Expect(state).ToContainTextAsync("Tags: Design. Searches: 2.");
            // Back in the input, as a reader who goes on to type is: the press on the row left focus in the list.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");
            await input.ClickAsync();
            await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "true");
            await input.FillAsync("sal");
            await Expect(scope.Locator("[data-ui-listbox-option]:visible")).ToHaveTextAsync(["Sales"]);

            // The answer no longer holds Design's option, and its pill stands all the same.
            await Expect(trigger.Locator("[data-value]")).ToHaveTextAsync(["Design"]);
            await Expect(state).ToContainTextAsync("Tags: Design. Searches: 3.");
        });
    });

    [Fact]
    public Task A_file_upload_takes_files_chosen_dropped_or_reached_by_keyboard_and_says_how_far_it_has_read_them() => RunAsync(async () =>
    {
        await OpenUiPageAsync("file-upload", "File upload");
        var basic = Page.Locator("[data-testid='ui-upload']");
        var inline = Page.Locator("[data-testid='ui-upload-inline']");

        await StepAsync("every example on the page renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-upload|ui-upload-inline|ui-upload-progress|ui-upload-disabled|ui-upload-custom|ui-upload-single|ui-upload-multiple|ui-file-picker"));

        await StepAsync("a file upload takes chosen files, lists them and removes one", async () =>
        {
            var upload = basic.Locator("[data-ui-file-upload]");
            await upload.ScrollIntoViewIfNeededAsync();

            // A click anywhere on the area opens the picker: the area is a <label> around the input.
            var chooser = await Page.RunAndWaitForFileChooserAsync(
                () => upload.Locator("[data-ui-file-upload-dropzone]").ClickAsync());
            Assert.True(chooser.IsMultiple);
            await chooser.SetFilesAsync(new[]
            {
                new FilePayload { Name = "march.png", MimeType = "image/png", Buffer = [1, 2, 3] },
                new FilePayload { Name = "april.jpg", MimeType = "image/jpeg", Buffer = new byte[2048] },
            });

            // OnFiles handed the page both; it drew an item for each under the one that was there, with its size.
            var items = basic.Locator("[data-ui-file-item]");
            await Expect(items).ToHaveCountAsync(3, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await Expect(items.Nth(0)).ToContainTextAsync("159 KB");
            await Expect(items.Nth(0).Locator("[data-slot='image'] img")).ToBeVisibleAsync();
            await Expect(items.Nth(1)).ToContainTextAsync("march.png");
            await Expect(items.Nth(1)).ToContainTextAsync("3 B");
            await Expect(items.Nth(2)).ToContainTextAsync("2 KB");

            await basic.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove file: march.png" })
                .ClickAsync();
            await Expect(items).ToHaveCountAsync(2, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await Expect(items.Nth(1)).ToContainTextAsync("april.jpg");
        });

        await StepAsync("a chosen picture is read in the browser and shown as its own preview", async () =>
        {
            // A real picture, one pixel square: the page reads its bytes through OpenReadStream (#1200).
            await basic.Locator("input[type=file]").SetInputFilesAsync(
                new FilePayload { Name = "dot.png", MimeType = "image/png", Buffer = Convert.FromBase64String(OnePixelPng) });

            // Found by its name: the step before left two items above it.
            var preview = basic.Locator("[data-ui-file-item]").Filter(new() { HasTextString = "dot.png" }).Locator("[data-slot='image'] img");
            await Expect(preview).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            Assert.Equal("data:image/png;base64," + OnePixelPng, await preview.GetAttributeAsync("src"));
            await Expect(preview).ToHaveJSPropertyAsync("naturalWidth", 1);
        });

        await StepAsync("a file upload is reached by keyboard, rings its dropzone and opens the picker on Space", async () =>
        {
            var upload = inline.Locator("[data-ui-file-upload]");
            await upload.ScrollIntoViewIfNeededAsync();

            // The real input holds the focus, out of sight; THE KEYBOARD RING is drawn on the dropzone beside it: 2px of
            // the app's accent, laid inside the dropzone, where no frame around it can cut it.
            await upload.Locator("input[type=file]").FocusAsync();
            await Page.Keyboard.PressAsync("Shift+Tab");
            await Page.Keyboard.PressAsync("Tab");
            await Expect(upload.Locator("input[type=file]")).ToBeFocusedAsync();
            var ring = await upload.Locator("[data-ui-file-upload-dropzone]").EvaluateAsync<string[]>(
                """
                async z => {
                  // Read once the ring has faded in: mid-way its colour is a mix, written in another space.
                  await Promise.all(z.getAnimations().map(a => a.finished.catch(() => null)));
                  const s = getComputedStyle(z);
                  const probe = document.body.appendChild(document.createElement('i'));
                  probe.style.color = s.getPropertyValue('--color-accent').trim();
                  const accent = getComputedStyle(probe).color;
                  probe.remove();
                  return [s.outlineStyle, s.outlineWidth, s.outlineOffset, s.outlineColor === accent ? 'accent' : s.outlineColor];
                }
                """);
            Assert.Equal(["solid", "2px", "-2px", "accent"], ring);

            var chooser = await Page.RunAndWaitForFileChooserAsync(() => Page.Keyboard.PressAsync("Space"));
            Assert.True(chooser.IsMultiple);
        });

        await StepAsync("a file dragged over an upload marks it and puts the input under the pointer", async () =>
        {
            var upload = inline.Locator("[data-ui-file-upload]");
            await upload.ScrollIntoViewIfNeededAsync();

            // At rest what is under the pointer is the dropzone; the input is a pixel, out of sight.
            Assert.NotEqual("INPUT", await UnderTheMiddleOf(upload));
            var dropzone = upload.Locator("[data-ui-file-upload-dropzone]");
            var atRest = await dropzone.EvaluateAsync<string[]>("z => [getComputedStyle(z).backgroundColor, getComputedStyle(z).borderTopColor]");

            // The runtime marks the area for a drag carrying FILES, and the input is then laid over all of it —
            // so the browser's own drop puts the files in it, and no script routes them.
            await upload.EvaluateAsync(
                @"zone => { const files = new DataTransfer(); files.items.add(new File(['x'], 'x.pdf'));
                            zone.querySelector('[data-ui-file-upload-dropzone]')
                                .dispatchEvent(new DragEvent('dragenter', {bubbles: true, dataTransfer: files})); }");
            await Expect(upload).ToHaveAttributeAsync("data-dragging", "");
            Assert.Equal("INPUT", await UnderTheMiddleOf(upload));

            // And it looks dragged over: the dropzone's fill and border darken, in the app's ONE sheet.
            await dropzone.EvaluateAsync("z => Promise.all(z.getAnimations().map(a => a.finished))");
            var draggedOver = await dropzone.EvaluateAsync<string[]>("z => [getComputedStyle(z).backgroundColor, getComputedStyle(z).borderTopColor]");
            Assert.NotEqual(atRest[0], draggedOver[0]);
            Assert.NotEqual(atRest[1], draggedOver[1]);

            await upload.EvaluateAsync(
                @"zone => { const files = new DataTransfer(); files.items.add(new File(['x'], 'x.pdf'));
                            zone.querySelector('[data-ui-file-upload-dropzone]')
                                .dispatchEvent(new DragEvent('dragleave', {bubbles: true, dataTransfer: files})); }");
            Assert.Null(await upload.GetAttributeAsync("data-dragging"));

            // A row of a sortable list dragged across is not an offer to upload it.
            await upload.EvaluateAsync(
                @"zone => { const text = new DataTransfer(); text.setData('text/plain', 'row');
                            zone.dispatchEvent(new DragEvent('dragenter', {bubbles: true, dataTransfer: text})); }");
            Assert.Null(await upload.GetAttributeAsync("data-dragging"));
        });

        await StepAsync("a dropped file reaches the page like a chosen one", async () =>
        {
            var upload = inline.Locator("[data-ui-file-upload]");
            await upload.ScrollIntoViewIfNeededAsync();
            var path = Path.Combine(Path.GetTempPath(), $"rask-drop-{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(path, "hello");

            try
            {
                // The browser's own drag pipeline, not a synthetic event: only that fills an input on a drop.
                var box = (await upload.BoundingBoxAsync())!;
                var (edgeX, edgeY) = (box.X + 6, box.Y + 6);
                var (midX, midY) = (box.X + (box.Width / 2), box.Y + (box.Height / 2));
                var cdp = await Page.Context.NewCDPSessionAsync(Page);
                foreach (var (type, x, y) in new[]
                         {
                             ("dragEnter", edgeX, edgeY), ("dragOver", edgeX, edgeY), ("dragOver", midX, midY),
                             ("drop", midX, midY),
                         })
                {
                    await cdp.SendAsync("Input.dispatchDragEvent", new Dictionary<string, object>
                    {
                        ["type"] = type,
                        ["x"] = x,
                        ["y"] = y,
                        ["data"] = new Dictionary<string, object>
                        {
                            ["items"] = Array.Empty<object>(),
                            ["files"] = new[] { path },
                            ["dragOperationsMask"] = 1,
                        },
                    });
                }

                await Expect(inline.Locator("[data-ui-file-item]").Last).ToContainTextAsync(
                    Path.GetFileName(path), new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
                Assert.Null(await upload.GetAttributeAsync("data-dragging"));
            }
            finally
            {
                File.Delete(path);
            }
        });

        await StepAsync("a disabled upload takes no press and a custom one takes a file all the same", async () =>
        {
            var disabled = Page.Locator("[data-testid='ui-upload-disabled'] [data-ui-file-upload]");
            await disabled.ScrollIntoViewIfNeededAsync();

            Assert.Equal("none", await disabled.Locator("[data-ui-file-upload-dropzone]")
                .EvaluateAsync<string>("z => getComputedStyle(z).pointerEvents"));

            // Markup of the page's own in place of the dropzone: the same input behind it.
            var custom = Page.Locator("[data-testid='ui-upload-custom']");
            await custom.Locator("input[type=file]").SetInputFilesAsync(
                new FilePayload { Name = "me.png", MimeType = "image/png", Buffer = [1, 2, 3] });
            await Expect(custom).ToContainTextAsync(
                "Chosen: me.png", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
        });

        await StepAsync("an upload says how far its files have been read and rests once the page has them", async () =>
        {
            var progress = Page.Locator("[data-testid='ui-upload-progress']");
            var upload = progress.Locator("[data-ui-file-upload]");
            await upload.ScrollIntoViewIfNeededAsync();
            var atRest = await upload.EvaluateAsync<string>("u => getComputedStyle(u).getPropertyValue('--ui-file-upload-progress')");
            await upload.EvaluateAsync(
                @"u => { window.seen = [];
                         const note = () => window.seen.push((u.hasAttribute('data-loading') ? 'loading' : 'idle') + ' '
                             + u.style.getPropertyValue('--rask-progress') + ' '
                             + getComputedStyle(u.querySelector('[data-ui-file-upload-dropzone]')).getPropertyValue('--ui-file-upload-progress'));
                         new MutationObserver(note).observe(u, { attributes: true }); }");

            // Three reads of 64 kB: each is a task of its own and the observer notes every one, so the file is seen
            // part-way on any machine. No more than three, because a handler that has outlived its repaint budget
            // repaints its component at every await, and this handler's component is the whole page: two dozen
            // reads were two dozen page renders on a slow runner and outlasted the wait (CI run 38281784445).
            await upload.Locator("input[type=file]").SetInputFilesAsync(
                new FilePayload { Name = "film.bin", MimeType = "application/octet-stream", Buffer = new byte[150_000] });
            await Expect(progress.Locator("[data-ui-file-item]")).ToContainTextAsync(
                "film.bin", new LocatorAssertionsToContainTextOptions { Timeout = 60_000 });
            await Expect(upload).Not.ToHaveAttributeAsync(
                "data-loading", "", new LocatorAssertionsToHaveAttributeOptions { Timeout = 15_000 });
            var seen = await Page.EvaluateAsync<string[]>("() => window.seen");

            // Marked at once, at nothing; then what the handler has read, which the dropzone's bar takes its width from.
            Assert.Equal("0%", atRest.Trim());
            Assert.Contains("loading 0% 0%", seen);
            Assert.Contains("loading 100% 100%", seen);
            Assert.Contains(seen, s => Between(s) is > 0 and < 100);
            Assert.Equal(string.Empty, await upload.EvaluateAsync<string>("u => u.style.getPropertyValue('--rask-progress')"));
        });

        await StepAsync("a bound file picker keeps the picked file for the submit and refuses one too large", async () =>
        {
            var picker = Page.Locator("[data-testid='ui-file-picker']");

            await picker.Locator("input[type=file]").SetInputFilesAsync(
                new FilePayload { Name = "huge.pdf", MimeType = "application/pdf", Buffer = new byte[150_000] });
            await Expect(picker).ToContainTextAsync("The file is too large.");
            await picker.Locator("input[type=file]").SetInputFilesAsync(
                new FilePayload { Name = "scan.pdf", MimeType = "application/pdf", Buffer = new byte[2_048] });
            await Expect(picker.Locator("[data-ui-file-item]")).ToContainTextAsync("scan.pdf");
            await picker.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();

            await Expect(Page.Locator("#ui-file-picker-saved")).ToHaveTextAsync("Saved scan.pdf (2048 bytes).");
            await Expect(picker).Not.ToContainTextAsync("The file is too large.");
        });
    });

    // The whole percent of a note the observer took while loading, or -1.
    private static int Between(string note)
    {
        var parts = note.Split(' ');
        return parts is ["loading", var percent, ..] && int.TryParse(percent.TrimEnd('%'), out var value) ? value : -1;
    }

    private static Task<string> UnderTheMiddleOf(ILocator area) =>
        area.EvaluateAsync<string>(
            @"a => { const r = a.getBoundingClientRect();
                     return document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2).tagName; }");

}
