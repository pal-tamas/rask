using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     A Rask form filled and submitted as a person does: <c>await page.Fill(("Name", "Ann"), ("City", "Leeds"));</c>,
///     <c>await page.Submit();</c>, then <c>await page.FormErrors()</c> when it was refused.
/// </summary>
/// <remarks>
///     The form is the open dialog's when one is open (an editor over its list, <c>?edit=</c>), the page's first otherwise.
///     A field is found by its <c>name</c> — what <c>.Bind(() =&gt; m.City)</c> names it, <c>City</c> —; a listbox is
///     <see cref="Listbox" />'s, a checkbox <see cref="Controls.Tick" />'s.
/// </remarks>
public static class PageForms
{
    private const string DialogForm = "dialog[open] form";

    // What a field says is wrong with it.
    private const string FieldError = ":is([data-ui-error], [data-slot=field-error]):visible";

    // Where the page is: its path and query, as the page itself says it now.
    private const string Address = "() => location.pathname + location.search";

    private const string MovedFrom = "address => location.pathname + location.search !== address";

    private static readonly Regex Words = new(@"\S", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>Types each value into the form's field of that name, as a person types it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="fields">Each field's name and the value typed into it.</param>
    /// <returns>A task that completes once every field is filled.</returns>
    public static async Task Fill(this IPage page, params (string Field, string Value)[] fields)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(fields);
        var form = await Form(page).ConfigureAwait(false);
        foreach (var (field, value) in fields)
        {
            await form.Locator($"input[name=\"{field}\"], textarea[name=\"{field}\"]").First.FillAsync(value).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Presses the form's submit button and waits until the save is over: the server's answer to the submit is on the
    ///     page (the runtime's <c>data-rask-busy</c> mark is off, <see cref="PageSettling.WaitForRask(IPage, TimeSpan?)" />)
    ///     — a save that only redraws part of the page included —, or sooner, the form gave way (the page's address moved —
    ///     read off the page, so a move made before any wait listens still counts — or its dialog closed), a field says what
    ///     is wrong, or a toast or an alert says something — then for the page to settle (<see cref="PageSettling.Settled" />).
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>A task that completes once the save is over and the page has settled.</returns>
    public static async Task Submit(this IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var form = await Form(page).ConfigureAwait(false);
        var address = await page.EvaluateAsync<string>(Address).ConfigureAwait(false);
        var inDialog = await page.Locator(DialogForm).CountAsync().ConfigureAwait(false) > 0;
        await form.Locator("button[type=submit]").First.ClickAsync().ConfigureAwait(false);
        // Read off the page, never waited for as a navigation: the save moves the address within the document, often
        // before a WaitForURL begun after the click listens — which then waits out its whole timeout on a page that has
        // already moved on.
        var left = Quietly(Moved(page, address));
        var closed = inDialog ? Quietly(page.Locator(DialogForm).First.WaitForAsync(new() { State = WaitForSelectorState.Detached })) : left;
        var complained = Quietly(page.Locator("form " + FieldError).First.WaitForAsync());
        // a toast or an alert: not any status, as an empty list's line (Ui.Empty) is one too and says nothing of the save
        var told = Quietly(page.Locator("[data-ui-toast], [data-slot=toast], [role=alert]").Filter(new() { HasTextRegex = Words }).First.WaitForAsync());
        // The answer on the page, however the save ended: the submit's busy hold is taken in the click's own task, so this
        // never looks before it. Without it a save that only redraws a line waited out every other wait's full timeout.
        var answered = Quietly(page.WaitForRask());
        await Task.WhenAny(left, closed, complained, told, answered).ConfigureAwait(false);
        await page.Settled().ConfigureAwait(false);
    }

    /// <summary>What the form's fields say is wrong with them, in the form's order.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Each visible field message, trimmed.</returns>
    public static async Task<IReadOnlyList<string>> FormErrors(this IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var form = await Form(page).ConfigureAwait(false);
        var said = await form.Locator(FieldError).AllTextContentsAsync().ConfigureAwait(false);
        return [.. said.Select(text => text.Trim()).Where(text => text.Length > 0)];
    }

    private static async Task Moved(IPage page, string address)
    {
        var moved = await page.WaitForFunctionAsync(MovedFrom, address).ConfigureAwait(false);
        await moved.DisposeAsync().ConfigureAwait(false);
    }

    // The open dialog's form when there is one: an editor over its list. The page's first otherwise.
    private static async Task<ILocator> Form(IPage page) =>
        await page.Locator(DialogForm).CountAsync().ConfigureAwait(false) > 0 ? page.Locator(DialogForm).Last : page.Locator("form").First;

    // One way the save can end; the ways it did not end give up at the page's timeout, and are no failure.
    private static async Task Quietly(Task wait)
    {
        try
        {
            await wait.ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // it ended another way
        }
        catch (PlaywrightException)
        {
            // the page moved on under the wait
        }
    }
}
