using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     A form's <c>Ui.Select</c> listbox — a button over a drawn list of options, with a search field over a long one — an
///     option chosen in it by the field's label: <c>await Listbox.Choose(page, "Company", "Acme Ltd");</c>.
/// </summary>
/// <remarks>
///     The choice is made when the button says it: a render arriving from the host meanwhile can redraw the list under the
///     click, so the choice is made again, up to three times. An option the list does not show yet — a long list sends its
///     first page alone — is typed into its search field first.
/// </remarks>
public static class Listbox
{
    private const int Tries = 3;

    /// <summary>Chooses the first option holding <paramref name="option" /> in the listbox labelled <paramref name="field" /> on the page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="field">The select's label, exactly.</param>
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
    /// <param name="field">The select's label, exactly.</param>
    /// <param name="option">Text the option holds.</param>
    /// <returns>A task that completes once the button says the option.</returns>
    /// <exception cref="InvalidOperationException">The option was not chosen in three tries.</exception>
    public static Task Choose(ILocator scope, string field, string option) =>
        Choosing(scope, field, option, options => options.Filter(new() { HasText = option }));

    /// <summary>Chooses the option saying exactly <paramref name="option" />, spaces round it aside: "Diesel" and never "Diesel premium".</summary>
    /// <param name="scope">Where the select is.</param>
    /// <param name="field">The select's label, exactly.</param>
    /// <param name="option">What the option says.</param>
    /// <returns>A task that completes once the button says the option.</returns>
    /// <exception cref="InvalidOperationException">The option was not chosen in three tries.</exception>
    public static Task ChooseExactly(ILocator scope, string field, string option) =>
        Choosing(scope, field, option, options => options.Filter(new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(option) + "\\s*$", RegexOptions.None, TimeSpan.FromSeconds(1)) }));

    private static async Task Choosing(ILocator scope, string field, string option, Func<ILocator, ILocator> matching)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(option);
        var page = scope.Page;
        var button = scope.GetByRole(AriaRole.Combobox, new() { Name = field, Exact = true }).Last;
        var options = page.Locator("[role=option]:visible");
        var wanted = matching(options);
        for (var turn = 0; turn < Tries; turn++)
        {
            if (await options.CountAsync().ConfigureAwait(false) == 0)
            {
                await button.ClickAsync().ConfigureAwait(false);
                await options.First.WaitForAsync().ConfigureAwait(false);
            }

            // Searched only when the first page sent does not hold it: a search redraws the list under the pointer.
            var search = page.Locator("[data-ui-select-search] input:visible");
            if (await wanted.CountAsync().ConfigureAwait(false) == 0 && await search.CountAsync().ConfigureAwait(false) > 0)
            {
                await search.First.FillAsync(option).ConfigureAwait(false);
            }

            await wanted.First.ClickAsync().ConfigureAwait(false);
            try
            {
                await button.Filter(new() { HasText = option }).WaitForAsync(new() { Timeout = 4000 }).ConfigureAwait(false);
                return;
            }
            catch (TimeoutException)
            {
                // undone by a render that arrived meanwhile: chosen again
            }
        }

        throw new InvalidOperationException($"Could not choose \"{option}\" in {field}: the button never said it after {Tries} tries.");
    }
}
