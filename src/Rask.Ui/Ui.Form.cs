namespace Rask;

public static partial class Ui
{
    /// <summary>
    ///     A plain form over the component that draws it, its submit the visible call of an entry:
    ///     <c>Ui.Form.OnSubmit(() =&gt; Company.Update(Id, Name))[Ui.Field.Bind(() =&gt; Name), Ui.Button.Submit["Mentés"]]</c>.
    /// </summary>
    /// <remarks>
    ///     Not Flux's, which leaves the form to the page: the owner's (2026-12-07). The fields are the component's own
    ///     members; the entry's refusals are said under the field bound to the member of the name they give, case aside, a
    ///     row's <c>Parts[1].Quantity</c> under that row's control; what names no bound field at the form, or in a toast.
    /// </remarks>
    public static UiFormStart Form => default;
}
