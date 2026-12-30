using System.Linq.Expressions;

namespace Rask.Old;

/// <summary>
///     What a form control tells the <see cref="UiField" /> around it, so the label, the description and the
///     error find it without the call site naming an id.
/// </summary>
internal interface IUiFieldControl
{
    /// <summary>The id the control writes on its own element.</summary>
    string ControlId { get; }

    /// <summary>The model member the control is bound to, whose messages <see cref="UiError" /> shows.</summary>
    LambdaExpression? Bound { get; }

    /// <summary>
    ///     Whether the element the control puts its <c>aria-*</c> on can say <c>aria-required</c>. A slider and a
    ///     plain <c>group</c> cannot: ARIA has no such state for their roles.
    /// </summary>
    bool TakesAriaRequired => true;

    /// <summary>
    ///     Whether the control is part of one whose member must be filled, and so says <c>aria-required</c> though it is
    ///     bound to nothing itself: the day and the time of <c>Ui.DayAndTime</c>, the upload a bound field draws for a file.
    /// </summary>
    bool PartOfRequired => false;

    /// <summary>How the field the control draws around itself lays out: Flux's inline field for a checkbox or a switch.</summary>
    Ui.FieldVariant FieldVariant => Ui.FieldVariant.Block;

    /// <summary>Inline only: the control before its label rather than after.</summary>
    bool ControlFirst => false;
}
