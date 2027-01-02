using Rask.Core;

namespace Rask;

/// <summary>
///     ARIA attributes that follow the model: <c>Ui.Input.Bind(() =&gt; m.VatNumber).AriaRequired(() =&gt; m.IsCompany)</c>.
/// </summary>
public static class AriaRequiredSteps
{
    /// <summary>
    ///     Says the control must be filled — <c>aria-required="true"</c> — while <paramref name="when" /> holds: a field
    ///     required only in some cases, whose rule is the model's own (<c>IRules.Rules()</c>, an aggregate's
    ///     <c>Rules()</c>). Asked each time the control is drawn, so it follows the fields it reads as they change.
    /// </summary>
    /// <typeparam name="T">The control.</typeparam>
    /// <param name="element">The control.</param>
    /// <param name="when">Whether the field is required now: <c>() =&gt; m.IsCompany</c>.</param>
    /// <returns>The same control, for chaining.</returns>
    /// <remarks>
    ///     It announces; the rule refuses. While <paramref name="when" /> does not hold, nothing is written, so a field
    ///     its own type requires still says so.
    /// </remarks>
    public static T AriaRequired<T>(this T element, Func<bool> when)
        where T : Element
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(when);
        bool? required = when() ? true : null;
        return element.AriaRequired(required);
    }
}
