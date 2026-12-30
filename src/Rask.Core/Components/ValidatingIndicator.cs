using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Rask.Core.Components;

/// <summary>
///     Draws its template while an asynchronous rule of one bound field is still running, and for
///     <see cref="EditContext.ValidatingStickyMs" /> after it, so that a quick check is seen. Draws nothing otherwise.
/// </summary>
[RaskChainGroup(typeof(global::Rask.Validation), "Indicator")]
public sealed partial class ValidatingIndicator : Component
{
    // After EditContext.IsValidating(field) flips back to false, keep the
    // template rendered for ValidatingStickinessMs after the last
    // PendingCount > 0 reading. Smooths out very-short validation windows (a
    // 400ms async check would otherwise leave just a ~400ms DOM presence —
    // too brief for screen-readers / load-balanced Playwright polling to
    // reliably catch). The sticky state lives on the EditContext's FieldState
    // (see <see cref="EditContext.IsValidating(FieldIdentifier)" />) so it
    // survives the generic factory's per-render `new()` instantiation; the
    // EditContext also schedules a single timer-driven dismissal render at
    // sticky-window expiry.

    /// <summary>
    ///     The field whose check to watch, as the same expression the control was bound to: <c>() =&gt; model.Username</c>.
    /// </summary>
    public LambdaExpression? For { get; set; }

    /// <summary>
    ///     Your own markup for the wait: <c>Validation.Indicator.Template(() =&gt; Span["Checking…"]).For(() =&gt; _model.Username)</c>.
    ///     Required, and written first.
    /// </summary>
    public required Func<Component> Template { get; set; }

    // Reads EditContext.ShouldShowValidatingIndicator(field) in Render() — auto-latches the cache
    // opt-out; see ValidationMessage for the rationale.

    protected override Component? Render()
    {
        var ctx = EditContextScope.Current;
        if (ctx is null || For is null)
        {
            return new Fragment();
        }

        var acc = ExpressionAccessor.Parse(For);
        return ctx.ShouldShowValidatingIndicator(acc.Field) ? Template() : new Fragment();
    }
}
