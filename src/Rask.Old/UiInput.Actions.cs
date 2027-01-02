namespace Rask.Old;

// What sits at the end of the box: the shortcut, the clear buttons (what was typed, and a stored value on save), the copy
// and reveal buttons, the trailing icon.
public sealed partial class UiInput<T>
{
    private Component? Trailing(string inputId, Component? storedClear = null)
    {
        Component?[] parts =
        [
            Kbd is { } kbd ? Span.Class("pe-2")[kbd] : null,
            ShowsClear ? ClearButton(inputId) : null,
            storedClear,
            Copyable == true ? CopyButton(inputId) : null,
            Viewable == true ? ViewButton(inputId) : null,
            IconTrailing is { } icon ? Glyph(icon) : null,
        ];

        return parts.All(part => part is null) ? null : Div.Class(UiInputLook.Trailing)[parts];
    }

    // Always rendered and hidden by CSS while the input is empty, so it appears with the first keystroke
    // rather than with the next round trip. Out of the tab order, as Flux's is: Backspace clears too.
    // The runtime empties the field in the click (`data-rask-clear`), tells the page with a real `input` and
    // `change`, and leaves the focus in the field — which is what Flux's script does.
    private static Component ClearButton(string inputId) =>
        ActionButton(RaskStrings.Get(RaskString.InputClear, "Clear input"), ("ui-clear-button", string.Empty), ("rask-clear", inputId))
            .Class(UiInputLook.Action, UiInputLook.Clear)
            .TabIndex(-1)[
            Ui.Icon.Name(Ui.IconName.XMark).Mini
        ];

    // The clipboard is written in the click's own call stack by the runtime (`data-rask-copy`): a handler that
    // ran a round trip later would no longer hold the gesture the clipboard asks for. The button then carries
    // `data-copied` for two seconds, which is what shows the tick.
    private static Component CopyButton(string inputId) =>
        ActionButton(RaskStrings.Get(RaskString.InputCopy, "Copy to clipboard"), ("rask-copy", inputId))
            .Class(UiInputLook.Action)[
            Ui.Icon.Name(Ui.IconName.ClipboardDocumentCheck).Mini.Class(UiInputLook.Copied),
            Ui.Icon.Name(Ui.IconName.ClipboardDocument).Mini.Class(UiInputLook.NotCopied)
        ];

    // Showing what was typed is the browser's own business, as it is Flux's: the runtime turns the field into
    // text and back (`data-rask-view`) and says which on the button, `data-viewable-open`, where Flux says it.
    // Nothing is sent, so nothing typed since is at stake in a render.
    private static Component ViewButton(string inputId) =>
        ActionButton(RaskStrings.Get(RaskString.InputTogglePassword, "Toggle password visibility"), ("rask-view", inputId))
            .Class(UiInputLook.Action)[
            Ui.Icon.Name(Ui.IconName.EyeSlash).Mini.Class(UiInputLook.Viewing),
            Ui.Icon.Name(Ui.IconName.Eye).Mini.Class(UiInputLook.NotViewing)
        ];

    // One data bag per button: a second .Data call would replace the first.
    private static HTMLButtonElement ActionButton(string label, params (string Name, string Value)?[] marks)
    {
        var data = new Dictionary<string, string?>(StringComparer.Ordinal) { ["ui-button"] = string.Empty };
        foreach (var mark in marks)
        {
            if (mark is (var name, var value))
            {
                data[name] = value;
            }
        }

        return Button.Type(ButtonType.Button).Aria("label", label).Data(data);
    }
}
