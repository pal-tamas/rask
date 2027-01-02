using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     A form's <c>Ui.Select</c>, a button over a list of options, or its <c>Ui.Combobox</c>, a field that is typed into over one: an
///     option chosen in it by the field's label, or by the member it is bound to as <see cref="PageForms.Fill" /> finds a
///     field: <c>await Listbox.Choose(page, "Company", "Acme Ltd");</c>, <c>await Listbox.Choose(row, "CompanyId", "Acme Ltd");</c>.
/// </summary>
/// <remarks>
///     <para>
///         The label is matched exactly; a select whose label says more (a "Required" badge) or that has none (a select in a
///         form's table row) is found by its bound member instead — <c>.Bind(() =&gt; m.CompanyId)</c> is <c>CompanyId</c>,
///         <c>.Bind(() =&gt; m.Opening.Yard)</c> is <c>Opening.Yard</c>.
///     </para>
///     The choice is made when the control says it (its words, its value, or a chip beside it): a render arriving from the host meanwhile can redraw the list under the
///     click, so the choice is made again, up to three times. An option the list does not show yet — a long list sends its
///     first page alone — is typed into its search field first.
/// </remarks>
public static class Listbox
{
    private const int Tries = 3;

    // Whether the control says the option: a button in its words, a field as its value once its list has closed, one that takes several as a chip beside it.
    private const string Says = """
        ([control, option]) => {
            const says = text => text.replace(/\s+/g, ' ').toLowerCase().includes(option.replace(/\s+/g, ' ').trim().toLowerCase());
            const chips = control.closest('[data-slot=combobox-chips]');
            if (chips) return [...chips.children].some(chip => !chip.contains(control) && says(chip.textContent));
            return control.localName === 'input' ? control.getAttribute('aria-expanded') !== 'true' && says(control.value) : says(control.textContent);
        }
        """;

    /// <summary>Chooses the first option holding <paramref name="option" /> in the listbox labelled <paramref name="field" /> on the page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="field">The select's label, exactly, or the member it is bound to.</param>
    /// <param name="option">Text the option holds.</param>
    /// <returns>A task that completes once the button says the option.</returns>
    /// <exception cref="InvalidOperationException">The option was not chosen in three tries.</exception>
    public static Task Choose(IPage page, string field, string option)
    {
        ArgumentNullException.ThrowIfNull(page);
        return Choose(page.Locator("body"), field, option);
    }

    /// <summary>
    ///     Chooses the first option holding <paramref name="option" /> in the listbox labelled <paramref name="field" />
    ///     within <paramref name="scope" /> — a dialog, a form's row — the last one there when a row repeats the field.
    /// </summary>
    /// <param name="scope">Where the select is: <c>page.Locator("dialog[open]")</c>.</param>
    /// <param name="field">The select's label, exactly, or the member it is bound to.</param>
    /// <param name="option">Text the option holds.</param>
    /// <returns>A task that completes once the button says the option.</returns>
    /// <exception cref="InvalidOperationException">The option was not chosen in three tries.</exception>
    public static Task Choose(ILocator scope, string field, string option) =>
        Choosing(scope, field, option, options => options.Filter(new() { HasText = option }));

    /// <summary>Chooses the option saying exactly <paramref name="option" />, spaces round it aside: "Box" and never "Box premium".</summary>
    /// <param name="scope">Where the select is.</param>
    /// <param name="field">The select's label, exactly, or the member it is bound to.</param>
    /// <param name="option">What the option says.</param>
    /// <returns>A task that completes once the button says the option.</returns>
    /// <exception cref="InvalidOperationException">The option was not chosen in three tries.</exception>
    public static Task ChooseExactly(ILocator scope, string field, string option) =>
        Choosing(scope, field, option, options => options.Filter(new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(option) + "\\s*$", RegexOptions.None, TimeSpan.FromSeconds(1)) })

            // a row with a detail under its words says both, and is called by its words
            .Or(options.And(options.Page.Locator($"[data-rask-list-text='{option.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal)}']"))));

    private static async Task Choosing(ILocator scope, string field, string option, Func<ILocator, ILocator> matching)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(option);
        var page = scope.Page;
        var button = await Button(scope, field).ConfigureAwait(false);
        var typed = await button.EvaluateAsync<bool>("control => control.localName === 'input'").ConfigureAwait(false);

        // Its own list and no other: one chosen in a moment ago is still on its way out, and holds the same rows as often as not.
        var list = await button.GetAttributeAsync("aria-controls").ConfigureAwait(false);
        var options = page.Locator(string.IsNullOrEmpty(list) ? "[role=option]:visible" : $"[id='{list}'] [role=option]:visible");
        var wanted = matching(options);
        for (var turn = 0; turn < Tries; turn++)
        {
            if (!string.Equals(await button.GetAttributeAsync("aria-expanded").ConfigureAwait(false), "true", StringComparison.Ordinal))
            {
                await button.ClickAsync().ConfigureAwait(false);
            }

            await options.First.WaitForAsync().ConfigureAwait(false);

            // Searched only when the first page sent does not hold it: a search redraws the list under the pointer.
            var search = typed ? button : page.Locator("[data-ui-select-search] input:visible");
            if (await wanted.CountAsync().ConfigureAwait(false) == 0 && await search.CountAsync().ConfigureAwait(false) > 0)
            {
                await search.First.FillAsync(option).ConfigureAwait(false);
            }

            await wanted.First.ClickAsync().ConfigureAwait(false);
            try
            {
                var control = await button.ElementHandleAsync().ConfigureAwait(false);
                var said = await page.WaitForFunctionAsync(Says, new object[] { control, option }, new() { Timeout = 4000 }).ConfigureAwait(false);
                await said.DisposeAsync().ConfigureAwait(false);
                return;
            }
            catch (TimeoutException)
            {
                // undone by a render that arrived meanwhile: chosen again
            }
        }

        throw new InvalidOperationException($"Could not choose \"{option}\" in {field}: it never said it after {Tries} tries.");
    }

    // The select labelled field, exactly; else the one bound to the member field names: its id is f- and the member's
    // path (f-companyid), a repeat's f-companyid-2 — the last one in the scope either way.
    private static async Task<ILocator> Button(ILocator scope, string field)
    {
        var labelled = scope.GetByRole(AriaRole.Combobox, new() { Name = field, Exact = true });
        var id = "f-" + Slug(field);
        var bound = scope.Locator($"[role=combobox]:is([id='{id}'], [id^='{id}-'])");
        await labelled.Or(bound).First.WaitForAsync().ConfigureAwait(false);
        if (await labelled.CountAsync().ConfigureAwait(false) > 0)
        {
            return labelled.Last;
        }

        // f-opening- would also take f-opening-yard: only a repeat's number may follow the member's own id
        var ids = await bound.EvaluateAllAsync<string[]>(
            "(found, id) => found.map(e => e.id).filter(each => each === id || /^-[0-9]+$/.test(each.slice(id.length)))", id).ConfigureAwait(false);
        return ids.Length > 0
            ? scope.Locator($"[role=combobox][id='{ids[^1]}']")
            : throw new InvalidOperationException($"No select is labelled \"{field}\" or bound to it.");
    }

    // As Rask derives a field's id from its bound member: letters and digits lower-cased, anything else a dash.
    private static string Slug(string member) =>
        string.Concat(member.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-')).Trim('-');
}
