using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Two hooks with a script of their own, in a real browser: the combination that presses a button (<c>data-rask-shortcut</c>) and the area that
///     says files are over it (<c>data-rask-dropzone</c>).
/// </summary>
public sealed class RuntimeHookShortcutTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // A drag over an element, as a browser says it: with files in the reader's hand, or with something of the page.
    private const string Drag = """
        ([type, id, files]) => {
            const data = new DataTransfer();
            if (files) data.items.add(new File(['a'], 'a.txt')); else data.setData('text/plain', 'a row');
            document.getElementById(id).dispatchEvent(new DragEvent(type, {bubbles: true, dataTransfer: data}));
            return document.getElementById('area').hasAttribute('data-dragging');
        }
        """;

    [Fact]
    public async Task A_combination_presses_its_button_and_a_drop_area_says_files_are_over_it()
    {
        await using var session = await HookSession.OpenAsync<ShortcutHookPage>(playwright, journey: nameof(RuntimeHookShortcutTests));
        var page = session.Page;
        await session.HooksLoadedAsync();
        await page.WaitForLoadStateAsync(Microsoft.Playwright.LoadState.NetworkIdle);

        await session.StepAsync("the whole combination presses, a part of it or more than it does not", async () =>
        {
            await page.Keyboard.PressAsync("k");
            await page.Keyboard.PressAsync("ControlOrMeta+Shift+k");
            await page.Keyboard.PressAsync("ControlOrMeta+k");

            await Expect(page.Locator("#pressed")).ToHaveTextAsync("find");
        });

        await session.StepAsync("a key alone presses, and is a letter in a field", async () =>
        {
            await page.Keyboard.PressAsync("n");
            await Expect(page.Locator("#pressed")).ToHaveTextAsync("find new");
            await page.FocusAsync("#field");
            await page.Keyboard.PressAsync("n");
            await page.Keyboard.PressAsync("ControlOrMeta+k");

            await Expect(page.Locator("#pressed")).ToHaveTextAsync("find new find");
            await Expect(page.Locator("#field")).ToHaveValueAsync("n");
        });

        await session.StepAsync("a disabled button is not pressed, and the key stays the browser's", async () =>
        {
            await page.EvaluateAsync("() => { document.activeElement.blur(); addEventListener('keydown', e => window.kept = !e.defaultPrevented); }");
            await page.Keyboard.PressAsync("x");

            Assert.True(await page.EvaluateAsync<bool>("() => window.kept"));
            await Expect(page.Locator("#pressed")).ToHaveTextAsync("find new find");
        });

        await session.StepAsync("files over the area or a child of it mark it until they leave or drop", async () =>
        {
            Assert.True(await DragAsync("dragenter", "area", true));
            Assert.True(await DragAsync("dragenter", "inside", true));
            Assert.True(await DragAsync("dragleave", "area", true));
            Assert.False(await DragAsync("dragleave", "inside", true));
            Assert.True(await DragAsync("dragenter", "inside", true));
            Assert.False(await DragAsync("drop", "inside", true));
        });

        await session.StepAsync("a row of the page over it does not, and a render under the files keeps the mark", async () =>
        {
            Assert.False(await DragAsync("dragenter", "area", false));
            Assert.True(await DragAsync("dragenter", "area", true));
            await page.Keyboard.PressAsync("n");
            await Expect(page.Locator("#area")).ToHaveTextAsync("drop here 4");

            await Expect(page.Locator("#area")).ToHaveAttributeAsync("data-dragging", "");
        });

        Task<bool> DragAsync(string type, string id, bool files) => page.EvaluateAsync<bool>(Drag, new object[] { type, id, files });
    }

    private sealed partial class ShortcutHookPage : Component
    {
        private readonly List<string> _pressed = [];

        protected override Component? Render() =>
            Main[
                Button.Id("find").Data("rask-shortcut", "mod+k").OnClick(() => _pressed.Add("find"))["Find"],
                Button.Id("new").Data("rask-shortcut", "n").OnClick(() => _pressed.Add("new"))["New"],
                Button.Id("off").Disabled().Data("rask-shortcut", "x").OnClick(() => _pressed.Add("off"))["Off"],
                Input.Value(string.Empty).Id("field").Aria("label", "Field"),
                P.Id("pressed")[string.Join(' ', _pressed)],
                Div.Id("area").Data("rask-dropzone").Title($"{_pressed.Count}")[Span.Id("inside")[$"drop here {_pressed.Count}"]]
            ];
    }
}
