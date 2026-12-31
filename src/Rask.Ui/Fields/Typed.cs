namespace Rask;

/// <summary>Says of the browser's own control what the kit's says of the typing: in one place, so that no control leaves a step out.</summary>
internal static class Typed
{
    internal static HTMLInputElement<T> On<T>(HTMLInputElement<T> control, ITyped says) =>
        Heard(control, says).ReadOnly(says.ReadOnly == true).Autofocus(says.Autofocus == true).MinLength(says.MinLength).MaxLength(says.MaxLength).Autocomplete(says.Autocomplete)
            .Autocapitalize(says.Autocapitalize).Autocorrect(says.Autocorrect).InputMode(says.InputMode).EnterKeyHint(says.EnterKeyHint);

    internal static HTMLTextAreaElement<T> On<T>(HTMLTextAreaElement<T> control, ITyped says) =>
        Heard(control, says).ReadOnly(says.ReadOnly == true).Autofocus(says.Autofocus == true).MinLength(says.MinLength).MaxLength(says.MaxLength).Autocomplete(says.Autocomplete)
            .Autocapitalize(says.Autocapitalize).Autocorrect(says.Autocorrect).InputMode(says.InputMode).EnterKeyHint(says.EnterKeyHint);

    private static TControl Heard<TControl>(TControl control, ITyped says)
        where TControl : Element => control.Spellcheck(says.Spellcheck).Ref(says.Ref).OnKeyDown(says.OnKeyDown).OnFocus(says.OnFocus).OnBlur(says.OnBlur);
}
