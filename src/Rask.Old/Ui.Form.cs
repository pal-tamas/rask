namespace Rask.Old;

public static partial class Ui
{
    /// <summary>
    ///     A form over an entry's request, its submit the visible call that hands it to the entry:
    ///     <c>Ui.Form.Model(Model).OnSubmit(r =&gt; Company.Create(r))[r =&gt; [Ui.Field.Bind(() =&gt; r.Name), Ui.Button.Submit["Mentés"]]]</c>
    ///     over a request the page holds, or <c>Ui.Form.Model(Model)</c> over a <c>Query</c> that reads one, for an update.
    /// </summary>
    /// <remarks>
    ///     Not Flux's, which leaves the form to the page: the owner's (2026-12-07). The same idea as <c>Form.Model(m)</c>:
    ///     the request is the form's model, so every rule the entry has is asked as its fields are left and on submit, and
    ///     its refusals are said under the field bound to the member of the name they give, case aside, a row's
    ///     <c>Parts[1].Quantity</c> under that row's control; what names no bound field at the form, or in a toast.
    /// </remarks>
    public static UiFormStart Form => default;
}
