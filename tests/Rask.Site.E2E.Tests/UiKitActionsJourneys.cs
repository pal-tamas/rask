using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's actions — dropdown, context menu, command palette, modal and button — on their pages in the UI tab, in
///     a browser: one journey per page, each over one load of it. What the journeys share; they run in three classes,
///     <see cref="UiKitActionsTests" />, <see cref="UiKitModalTests" /> and <see cref="UiKitPaletteAndButtonTests" />, so
///     that xUnit runs them side by side rather than one after another.
/// </summary>
/// <remarks>
///     <para>
///         The unit tests assert the markup: which classes a set of props writes. They cannot
///         assert the two things that actually break. The first is that a class STYLES anything —
///         <c>ToHtml()</c> renders exactly the class the call site asked for whether or not the sheet
///         emitted a rule for it, so an unstyled component passes every markup assertion and appears as
///         a zero-sized box only in a browser. The second is that a callback runs at all: a handler is
///         not in the static HTML, it is attached when the runtime boots.
///     </para>
///     <para>
///         So every check here is one of those two — visible with a real size, or press it and watch the
///         state change.
///     </para>
/// </remarks>
public abstract class UiKitActionsJourneys(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // The room an open modal is placed in. The page keeps a scrollbar's gutter while one is open (as Flux's
    // does), and the dialog is laid out beside it: the root's own box, which clientWidth does not report.
    protected const string Room = "() => [document.documentElement.getBoundingClientRect().width, innerHeight]";

    protected const string PageLock =
        "() => { const s = getComputedStyle(document.documentElement); return s.overflowY + '|' + s.pointerEvents + '|' + s.scrollbarGutter; }";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    // Waits for the dialog's own transitions — it grows or slides in over 150ms — rather than for a delay.
    protected static Task Settled(ILocator dialog) =>
        dialog.EvaluateAsync("d => Promise.all(d.getAnimations().map(a => a.finished.catch(() => {})))");

    // The words of the row that has focus: where the keyboard cursor is, to a screen reader.
    protected Task<string> FocusedRowAsync() =>
        Page.EvaluateAsync<string>(
            "() => { const a = document.activeElement; "
            + "return a && a.hasAttribute('data-active') && /^menuitem/.test(a.getAttribute('role') || '') ? a.textContent.trim() : ''; }");

    protected static async Task WaitForCursorAsync(Func<Task<string>> read, string expected)
    {
        var last = "";
        for (var i = 0; i < 50; i++)
        {
            last = await read();
            if (last.StartsWith(expected, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"the menu cursor never reached \"{expected}\" (it is on \"{last}\").");
    }
}
