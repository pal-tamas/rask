using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     <c>Ui.Composer</c> on a Server page: the keys that submit its form (<c>data-rask-submit-keys</c>) and the box
///     that grows with its text (<c>data-rask-grow</c>), in a real browser.
/// </summary>
/// <remarks>
///     Flux UI's composer, measured on its page: Enter is a new line and Cmd+Enter or Ctrl+Enter submits; with
///     <c>submit="enter"</c> Enter submits and Shift+Enter is a new line. The box grows a line at a time from
///     <c>rows</c> to <c>max-rows</c> and scrolls from there.
///     <para>
///         One journey over one host: the box growing and the placeholder's box at a desktop's width, the keys that
///         submit (each on a fresh load where the box must start empty), then the placeholder's box at a phone's
///         width.
///     </para>
/// </remarks>
public sealed class UiComposerHookTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Sent = "() => document.getElementById('sent').textContent";

    private const string NoteHeight = "() => document.getElementById('f-note').offsetHeight";

    private const string NoteLine = "() => parseFloat(getComputedStyle(document.getElementById('f-note')).lineHeight)";

    // Fitted once the hooks have loaded: the box then says its height.
    private const string NoteFitted = "() => document.getElementById('f-note').style.height !== ''";

    [Fact]
    public async Task A_composer_grows_with_its_text_and_its_keys_send_the_form_at_a_desktops_width_and_a_phones()
    {
        await using var session = await HookSession.OpenAsync<ComposerHookPage>(playwright, journey: nameof(UiComposerHookTests));
        var page = session.Page;
        var (wide, wideLine) = (0, 0);

        await session.StepAsync("the box grows a line at a time to its last line and scrolls from there", async () =>
        {
            await page.FocusAsync("#f-prompt");
            var rest = await page.EvaluateAsync<int>("() => document.getElementById('f-prompt').offsetHeight");
            var line = await page.EvaluateAsync<int>("() => parseFloat(getComputedStyle(document.getElementById('f-prompt')).lineHeight)");
            var heights = new List<string>();

            for (var enter = 0; enter < 4; enter++)
            {
                await page.Keyboard.PressAsync("Enter");
                heights.Add(await page.EvaluateAsync<string>("() => { const t = document.getElementById('f-prompt'); return t.offsetHeight + ' ' + getComputedStyle(t).overflowY; }"));
            }

            // Two lines fit the two rows; the third grows it a line; the fourth passes the most it may show.
            var grown = rest + line;
            Assert.Equal([$"{rest} hidden", $"{grown} hidden", $"{grown} auto", $"{grown} auto"], heights);
            Assert.Equal(string.Empty, await page.EvaluateAsync<string>(Sent));
        });

        await session.StepAsync("a placeholder that fits a desktop's line keeps the box one row tall", async () =>
        {
            await page.WaitForFunctionAsync(NoteFitted, null, new() { Timeout = 5_000 });

            wide = await page.EvaluateAsync<int>(NoteHeight);
            wideLine = await page.EvaluateAsync<int>(NoteLine);

            Assert.True(wide > wideLine, $"the box is {wide} tall for a line of {wideLine}");
        });

        await session.StepAsync("on a fresh load Ctrl+Enter sends the form with what was typed and Enter alone starts a new line", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/");
            await page.FocusAsync("#f-prompt");
            await page.Keyboard.TypeAsync("Hello");
            await page.Keyboard.PressAsync("Enter");
            await page.Keyboard.TypeAsync("there");

            await page.Keyboard.PressAsync("Control+Enter");

            await page.WaitForFunctionAsync("() => document.getElementById('sent').textContent === 'Hello\\nthere'", null, new() { Timeout = 5_000 });
            Assert.Equal("Hello\nthere", await page.InputValueAsync("#f-prompt"));
        });

        await session.StepAsync("with Enter asked for, Enter sends and Shift+Enter starts a new line", async () =>
        {
            await page.FocusAsync("#f-quick");
            await page.Keyboard.TypeAsync("One");
            await page.Keyboard.PressAsync("Shift+Enter");
            await page.Keyboard.TypeAsync("Two");

            await page.Keyboard.PressAsync("Enter");

            await page.WaitForFunctionAsync("() => document.getElementById('sent').textContent === 'One\\nTwo'", null, new() { Timeout = 5_000 });
            Assert.Equal("One\nTwo", await page.InputValueAsync("#f-quick"));
        });

        await session.StepAsync("on a fresh load Meta+Enter sends the form too", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/");
            await page.FocusAsync("#f-prompt");
            await page.Keyboard.TypeAsync("Hi");

            await page.Keyboard.PressAsync("Meta+Enter");

            await page.WaitForFunctionAsync("() => document.getElementById('sent').textContent === 'Hi'", null, new() { Timeout = 5_000 });
            Assert.Equal("Hi", await page.InputValueAsync("#f-prompt"));
        });

        await session.StepAsync("a placeholder that wraps on a phone makes the box as tall as it from the first paint", async () =>
        {
            await page.SetViewportSizeAsync(390, 844);
            await page.GotoAsync(session.BaseUrl + "/");
            await page.WaitForFunctionAsync(NoteFitted, null, new() { Timeout = 5_000 });

            var narrow = await page.EvaluateAsync<int>(NoteHeight);
            var narrowLine = await page.EvaluateAsync<int>(NoteLine);

            // One row on a desktop; on a phone the placeholder takes a second line, and so does the box — the same
            // padding and border around both.
            Assert.Equal(wide - wideLine, narrow - (2 * narrowLine));
        });
    }
}

/// <summary>Two composers in their forms: Ctrl/Cmd + Enter, three lines at most; and Enter.</summary>
public sealed partial class ComposerHookPage : Component
{
    private readonly Chat _chat = new();
    private string _sent = string.Empty;

    protected override Component? HeadAssets => [Markup.Title["composer hook"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Form.Model(_chat).OnSubmit(_ => _sent = _chat.Prompt)[
            Ui.Composer.Bind(() => _chat.Prompt).Label("Prompt").MaxRows(3)
        ],
        Form.Model(_chat).OnSubmit(_ => _sent = _chat.Quick)[
            Ui.Composer.Bind(() => _chat.Quick).Label("Quick").Enter
        ],
        Form.Model(_chat)[
            Ui.Composer.Bind(() => _chat.Note).Label("Note").Inline().Rows(1)
                .Placeholder("Write a note for the whole team to read before tomorrow")
        ],
        P.Id("sent").Style("white-space:pre")[_sent]
    ];

    private sealed class Chat
    {
        public string Prompt { get; set; } = string.Empty;

        public string Quick { get; set; } = string.Empty;

        public string Note { get; set; } = string.Empty;
    }
}
