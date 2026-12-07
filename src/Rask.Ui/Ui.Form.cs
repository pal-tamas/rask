using Rask.Core.Forms;

namespace Rask;

public static partial class Ui
{
    /// <summary>
    ///     A form whose fields bind the members of an entry's request and whose submit is the visible call that hands it
    ///     to the entry: <c>Ui.Form.OnSubmit(() =&gt; Company.Create(R))[Ui.Field.Bind(() =&gt; R.Name), Ui.Button.Submit["Save"]]</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Not Flux's, which leaves the form to the page: the owner's (2026-12-07). The request is a field of the
    ///         component that draws the form (<c>Company.CreateRequest R = new();</c>); every request the component holds,
    ///         and its rows, answers to the form, so the entry's refusals — a member it may not be without, a value object's
    ///         rule, a <c>Conflict</c> naming a parameter, a row's <c>Parts[1].Quantity</c> — are said under the field bound to
    ///         the member of that name. What names no bound field is said at the form, or in a toast when nothing draws it.
    ///     </para>
    ///     <para>
    ///         Everything a <c>Form.Model(m)</c> takes it takes too: <c>.ConfirmLeave(…)</c>, <c>.Validate(…)</c>,
    ///         <c>[f =&gt; …]</c> for the submit's state. One per component: a second form is a component of its own.
    ///     </para>
    /// </remarks>
    public static HTMLFormElement<PlainForm> Form => Rask.Core.RaskMarkup.Form.Model(PlainForm.Current());
}
