using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The hooks a form field needs — copy, clear, masks, the switch's Enter, a range's big step, a closed
///     listbox button's keys and the one-time-code cells — in a real browser, with the page's own bound state.
/// </summary>
/// <remarks>
///     Measured on Flux UI's live pages on 2026-10-07. Its copyable input carries <c>data-copyable-copied</c> from
///     the click until 2012 ms after it; its clear button empties the field, hides itself and leaves focus in
///     the field; its switch toggles on Enter and on Space; its slider moves by <c>big-step</c> on Shift+Arrow
///     and PageUp/PageDown and fires <c>input</c> then <c>change</c>; its closed select ignores Enter and opens
///     on the vertical arrows without scrolling the page; and its otp input behaves as the cell tests below say,
///     key for key, including six keys with no delay between them arriving as six characters.
///     <para>
///         The <c>&lt;n&gt;</c> after a cell in the strings below is how many of its characters are selected: 1 on
///         the cell that has focus, so the next key replaces it. Six fast keys once ended <c>6&lt;0&gt;</c> on a slow
///         runner: a render writes the bound field twice, the second record was read after the hook had
///         answered the first, the echoes still waiting were forgotten, and the ones that then arrived emptied
///         the later cells and filled them again — the same six characters, the selection gone. The two
///         late-echo steps force that order, and the one where the echo and the next key share a task.
///     </para>
///     <para>
///         One journey over <see cref="FieldHookPage" />, in a context that may read and write the clipboard (the copy
///         button and the code's paste need it). Each step starts from a document of its own
///         (<see cref="HookSession.LoadAgainAsync" />), so the fields, the cells and what the page heard are the first render's again.
///     </para>
/// </remarks>
public sealed class RuntimeHookFieldTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Cells = "() => [...document.querySelectorAll('#otp input:not([type=hidden])')].map(i => (i.value || '_') + (document.activeElement === i ? '<' + (i.selectionEnd - i.selectionStart) + '>' : '')).join(' ')";

    // The test is the page here. It answers "1" late, the way a render does — the attribute, then the property —
    // and then answers "12". `sameTask` puts the first answer in the task that types "3", before the runtime's
    // observer has been told of it.
    private const string LateEcho = """
        sameTask => {
            const group = document.getElementById('otp-late');
            const bound = group.querySelector('input[type=hidden]');
            const cells = [...group.querySelectorAll('[aria-label]')];
            const answer = code => { bound.setAttribute('value', code); bound.value = code; };
            const later = () => new Promise(done => setTimeout(done, 0));
            cells.forEach(c => c.value = '');
            cells[0].focus();
            document.execCommand('insertText', false, '1');
            document.execCommand('insertText', false, '2');
            if (sameTask) answer('1');
            document.execCommand('insertText', false, '3');
            return later()
                .then(() => { if (!sameTask) answer('1'); })
                .then(later)
                .then(() => answer('12'))
                .then(later)
                .then(() => cells.map(c => c.value).join('') + '|' + bound.value);
        }
        """;

    [Fact]
    public async Task A_fields_hooks_copy_clear_mask_step_and_fill_a_code_as_Flux_does_with_the_pages_own_state()
    {
        await using var session = await HookSession.OpenAsync<FieldHookPage>(playwright, new()
        {
            ViewportSize = new() { Width = 1000, Height = 700 },
            Permissions = ["clipboard-read", "clipboard-write"],
        }, journey: nameof(RuntimeHookFieldTests));
        var page = session.Page;

        await session.StepAsync("A copy button writes the clipboard in the click and says so for two seconds", async () =>
        {
            await page.ClickAsync("#copy");
            await Expect(page.Locator("#copy[data-copied]")).ToHaveCountAsync(1, new() { Timeout = 500 });
            var clipboard = await page.EvaluateAsync<string>("() => navigator.clipboard.readText()");
            await page.WaitForTimeoutAsync(1_500);
            var stillSaysSo = await page.Locator("#copy[data-copied]").CountAsync();

            Assert.Equal("FLUX-1234", clipboard);
            Assert.Equal(1, stillSaysSo);
            await Expect(page.Locator("#copy[data-copied]")).ToHaveCountAsync(0, new() { Timeout = 1_000 });
        });

        await session.StepAsync("A clear button empties the bound field tells the page and leaves focus in it", async () =>
        {
            await session.LoadAgainAsync();
            await page.FillAsync("#name", "hello");
            await Expect(page.Locator("#echo")).ToHaveTextAsync("name=hello");
            await page.ClickAsync("#clear");

            await Expect(page.Locator("#echo")).ToHaveTextAsync("name=");
            Assert.Equal(string.Empty, await page.InputValueAsync("#name"));
            Assert.Equal("name", await session.FocusAsync());
        });

        // A combobox acts on five keys. Every letter typed into one used to be a round trip and a render of its
        // own, ahead of the `input` that says what the letter did.
        await session.StepAsync("A field that lists its keys sends the page no other", async () =>
        {
            await session.LoadAgainAsync();
            await page.FocusAsync("#listed");
            await page.Keyboard.TypeAsync("ab");
            await page.Keyboard.PressAsync("Enter");

            await Expect(page.Locator("#keys")).ToHaveTextAsync("keys=Enter listed=ab");
        });

        // The slow path, forced: the key and the read share one task, so no handler of the page's has run between
        // them. Emptied from that handler instead, a round trip later, the field lost what was typed since.
        await session.StepAsync("A key a field names to clear it empties it at the key and what is typed next stays", async () =>
        {
            await session.LoadAgainAsync();
            await page.FocusAsync("#listed");
            await page.Keyboard.TypeAsync("Tex");
            await Expect(page.Locator("#keys")).ToHaveTextAsync("keys= listed=Tex");

            var atTheKey = await page.EvaluateAsync<string>(
                "() => { const f = document.getElementById('listed'); f.dispatchEvent(new KeyboardEvent('keydown', {key: 'Escape', bubbles: true})); return f.value; }");
            await page.Keyboard.TypeAsync("Atlantis");

            Assert.Equal(string.Empty, atTheKey);
            await Expect(page.Locator("#keys")).ToHaveTextAsync("keys=Escape listed=Atlantis");
            Assert.Equal("Atlantis", await page.InputValueAsync("#listed"));
        });

        await session.StepAsync("A masked field shapes what is typed and the page receives the shaped value", async () =>
        {
            await session.LoadAgainAsync();
            await page.Locator("#phone").PressSequentiallyAsync("7a16x1234567890");
            var typed = await page.InputValueAsync("#phone");
            await page.Locator("#phone").EvaluateAsync("i => i.setSelectionRange(3, 3)");
            await page.Keyboard.TypeAsync("5");
            var inserted = await page.InputValueAsync("#phone");
            var caret = await page.Locator("#phone").EvaluateAsync<int>("i => i.selectionStart");
            await page.Keyboard.PressAsync("Backspace");

            Assert.Equal("(716) 123-4567", typed);
            Assert.Equal("(715) 612-3456", inserted);
            Assert.Equal(4, caret);
            // Flux leaves a deleted character deleted rather than pulling the next one under the caret.
            Assert.Equal("(71) 612-3456", await page.InputValueAsync("#phone"));
            await Expect(page.Locator("#phone-echo")).ToHaveTextAsync("phone=(71) 612-3456");
        });

        await session.StepAsync("An amount is grouped while it is typed", async () =>
        {
            await session.LoadAgainAsync();
            await page.Locator("#amount").PressSequentiallyAsync("1234567.891");

            Assert.Equal("1,234,567.89", await page.InputValueAsync("#amount"));
        });

        await session.StepAsync("A dot is the decimal mark where it groups no thousands, typed and pasted", async () =>
        {
            await session.LoadAgainAsync();
            await page.Locator("#amount-hu").PressSequentiallyAsync("1234.5");
            var typed = await page.InputValueAsync("#amount-hu");
            await page.FillAsync("#amount-hu", "12.5");
            var pasted = await page.InputValueAsync("#amount-hu");
            await page.FillAsync("#amount-hu", "1.234,56");
            var grouped = await page.InputValueAsync("#amount-hu");

            Assert.Equal(("1 234,5", "12,5", "1 234,56"), (typed, pasted, grouped));
        });

        await session.StepAsync("Enter toggles a switch and leaves a plain checkbox alone", async () =>
        {
            await session.LoadAgainAsync();
            await page.FocusAsync("#switch");
            await page.Keyboard.PressAsync("Enter");
            var on = await page.IsCheckedAsync("#switch");
            await page.Keyboard.PressAsync("Enter");
            await page.FocusAsync("#plain");
            await page.Keyboard.PressAsync("Enter");

            Assert.True(on);
            Assert.False(await page.IsCheckedAsync("#switch"));
            Assert.False(await page.IsCheckedAsync("#plain"));
        });

        await session.StepAsync("Shift and an arrow move a range by its big step and say so with input then change", async () =>
        {
            await session.LoadAgainAsync();
            await page.EvaluateAsync("() => { window.__events = []; for (const n of ['input', 'change']) document.getElementById('range').addEventListener(n, () => window.__events.push(n)); }");

            await page.FocusAsync("#range");
            await page.Keyboard.PressAsync("ArrowRight");
            var step = await page.InputValueAsync("#range");
            await page.EvaluateAsync("() => { window.__events = []; }");
            await page.Keyboard.PressAsync("Shift+ArrowRight");
            var big = await page.InputValueAsync("#range");
            var events = await page.EvaluateAsync<string[]>("() => window.__events");
            await page.Keyboard.PressAsync("PageDown");
            var paged = await page.InputValueAsync("#range");
            await page.Keyboard.PressAsync("End");
            await page.Keyboard.PressAsync("Shift+ArrowUp");

            // Flux's slider (min 0, max 1000, step 1, big-step 100) from 500: 501, 601, 501, and 1000 stays 1000.
            Assert.Equal("501", step);
            Assert.Equal("601", big);
            Assert.Equal(["input", "change"], events);
            Assert.Equal("501", paged);
            Assert.Equal("1000", await page.InputValueAsync("#range"));
        });

        await session.StepAsync("Enter does not press a closed listbox button and its arrows do not scroll the page", async () =>
        {
            await session.LoadAgainAsync();
            await page.FocusAsync("#listbox-button");
            await page.Keyboard.PressAsync("Enter");
            var afterEnter = await session.ShownAsync("#listbox");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowUp");
            var scrolled = await page.EvaluateAsync<double>("() => scrollY");
            await page.Keyboard.PressAsync("Space");

            Assert.False(afterEnter, "Enter opened the list; Flux's select stays shut on it");
            Assert.Equal(0, scrolled);
            Assert.True(await session.ShownAsync("#listbox"));
        });

        await session.StepAsync("A typed character moves to the next cell and the arrows stop at the first empty one", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#otp [aria-label] >> nth=0");
            await page.Keyboard.TypeAsync("123");
            var typed = await page.EvaluateAsync<string>(Cells);
            await page.Keyboard.PressAsync("ArrowLeft");
            await page.Keyboard.PressAsync("ArrowLeft");
            await page.Keyboard.TypeAsync("9");
            var replaced = await page.EvaluateAsync<string>(Cells);
            await page.Keyboard.PressAsync("ArrowRight");
            await page.Keyboard.PressAsync("ArrowRight");
            await page.Keyboard.TypeAsync("a");

            Assert.Equal("1 2 3 _<0> _ _", typed);
            Assert.Equal("1 9 3<1> _ _ _", replaced);
            Assert.Equal("1 9 3 _<0> _ _", await page.EvaluateAsync<string>(Cells));
            await Expect(page.Locator("#code")).ToHaveTextAsync("code=193");
        });

        await session.StepAsync("Backspace walks back and deleting closes the code up to the left", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#otp [aria-label] >> nth=0");
            await page.Keyboard.TypeAsync("1234");
            await page.ClickAsync("#otp [aria-label] >> nth=5");
            var pastTheEnd = await page.EvaluateAsync<string>(Cells);
            await page.Keyboard.PressAsync("Backspace");
            var stepped = await page.EvaluateAsync<string>(Cells);
            await page.Keyboard.PressAsync("Backspace");
            var deleted = await page.EvaluateAsync<string>(Cells);
            await page.ClickAsync("#otp [aria-label] >> nth=0");
            await page.Keyboard.PressAsync("Delete");

            Assert.Equal("1 2 3 4 _<0> _", pastTheEnd);
            Assert.Equal("1 2 3 4<1> _ _", stepped);
            Assert.Equal("1 2 3<1> _ _ _", deleted);
            Assert.Equal("2<1> 3 _ _ _ _", await page.EvaluateAsync<string>(Cells));
        });

        await session.StepAsync("A paste fills from the first cell whichever cell has focus", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#otp [aria-label] >> nth=0");
            await page.Keyboard.TypeAsync("123");
            await page.ClickAsync("#otp [aria-label] >> nth=1");
            await page.EvaluateAsync("() => navigator.clipboard.writeText('77')");
            await page.Keyboard.PressAsync("ControlOrMeta+V");
            var two = await page.EvaluateAsync<string>(Cells);
            await page.EvaluateAsync("() => navigator.clipboard.writeText('98 76-5a4321')");
            await page.Keyboard.PressAsync("ControlOrMeta+V");

            Assert.Equal("7 7 _<0> _ _ _", two);
            Assert.Equal("9 8 7 6 5 4<1>", await page.EvaluateAsync<string>(Cells));
            await Expect(page.Locator("#code")).ToHaveTextAsync("code=987654");
        });

        await session.StepAsync("Six keys with no delay between them arrive as six characters and survive the pages renders", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#otp [aria-label] >> nth=0");
            await page.Keyboard.TypeAsync("123456", new() { Delay = 0 });
            var typed = await page.EvaluateAsync<string>(Cells);
            await Expect(page.Locator("#code")).ToHaveTextAsync("code=123456");
            // Every late echo of "1", "12", … has been applied by now; none of them may have taken a cell back.
            await page.WaitForTimeoutAsync(300);

            Assert.Equal("1 2 3 4 5 6<1>", typed);
            Assert.Equal("1 2 3 4 5 6<1>", await page.EvaluateAsync<string>(Cells));
        });

        await session.StepAsync("Six characters inserted inside one task each land in their own cell", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#otp [aria-label] >> nth=0");
            await page.EvaluateAsync("() => { for (const c of '123456') document.execCommand('insertText', false, c); }");

            Assert.Equal("1 2 3 4 5 6<1>", await page.EvaluateAsync<string>(Cells));
            await Expect(page.Locator("#code")).ToHaveTextAsync("code=123456");
        });

        await session.StepAsync("A late echo written twice by one render does not forget the echoes still to come", async () =>
        {
            await session.LoadAgainAsync();
            var state = await page.EvaluateAsync<string>(LateEcho, false);

            Assert.Equal("123|123", state);
        });

        await session.StepAsync("An echo that arrives in the same task as the next key is still an echo", async () =>
        {
            await session.LoadAgainAsync();
            var state = await page.EvaluateAsync<string>(LateEcho, true);

            Assert.Equal("123|123", state);
        });

        await session.StepAsync("The cells follow the page when the page clears the code", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#otp [aria-label] >> nth=0");
            await page.Keyboard.TypeAsync("1234");
            await Expect(page.Locator("#code")).ToHaveTextAsync("code=1234");
            await page.ClickAsync("#reset");

            await Expect(page.Locator("#code")).ToHaveTextAsync("code=");
            await Expect(page.Locator("#otp [aria-label] >> nth=0")).ToHaveValueAsync(string.Empty);
            Assert.Equal("_ _ _ _ _ _", (await page.EvaluateAsync<string>(Cells)).Replace("<0>", string.Empty, StringComparison.Ordinal));
        });
    }

}

/// <summary>The attributes of the field hooks, around three fields the page binds.</summary>
public sealed partial class FieldHookPage : Component
{
    private const string Html = """
        <style>body { margin: 0; height: 3000px } #otp input { width: 24px }</style>
        <input id="secret" value="FLUX-1234" readonly>
        <button id="copy" type="button" data-rask-copy="secret">Copy</button>
        <input id="amount" data-rask-mask-money>
        <input id="amount-hu" data-rask-mask-money=", 2">
        <input id="switch" type="checkbox" role="switch">
        <form onsubmit="return false"><input id="plain" type="checkbox"></form>
        <input id="range" type="range" min="0" max="1000" step="1" value="500" data-rask-big-step="100">
        <button id="listbox-button" type="button" role="combobox" aria-haspopup="listbox" aria-expanded="false"
                popovertarget="listbox" data-rask-listbox-button>Choose</button>
        <div id="listbox" popover role="listbox">Options</div>
        <div id="otp-late" data-rask-otp><input type="hidden"><input aria-label="1 of 3"><input aria-label="2 of 3"><input aria-label="3 of 3"></div>
        """;

    private string _name = string.Empty;
    private string _phone = string.Empty;
    private string _code = string.Empty;
    private string _listed = string.Empty;
    private string _keys = string.Empty;

    protected override Component? HeadAssets => Markup.Title["field hooks"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("echo")[$"name={_name}"],
        P.Id("phone-echo")[$"phone={_phone}"],
        P.Id("code")[$"code={_code}"],
        Input.Value(_name).Id("name").OnInput(v => _name = v ?? string.Empty),
        Button.Id("clear").Data("rask-clear", "name")["Clear"],
        P.Id("keys")[$"keys={_keys} listed={_listed}"],
        Input
            .Value(_listed)
            .Id("listed")
            .Attributes(("data-rask-keys", "Enter Escape"), ("data-rask-clear-keys", "Escape"))
            .OnInput(v => _listed = v ?? string.Empty)
            .OnKeyDown(e => _keys += e.Key),
        Input.Value(_phone).Id("phone").Data("rask-mask", "(999) 999-9999").OnInput(v => _phone = v ?? string.Empty),
        Div.Id("otp").Data("rask-otp", "numeric")[
            Input.Value(_code).Type(InputType.Hidden).OnInput(v => _code = v ?? string.Empty),
            Enumerable.Range(1, 6).Select(i => (Component)Input.Of<string>().AriaLabel($"Character {i} of 6").Attributes(("inputmode", "numeric"))).ToArray()
        ],
        Button.Id("reset").OnClick(() => _code = string.Empty)["Reset"],
        Div[Raw.Value(Html)]
    ];
}
