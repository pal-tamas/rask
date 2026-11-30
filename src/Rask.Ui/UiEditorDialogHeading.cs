using Rask.Core.Forms;

namespace Rask;

/// <summary>
///     The heading of the form in a <see cref="UiEditorDialog" />, for a form that names its record once it has read it:
///     <c>Ui.EditorDialogHeading[$"{name} módosítása"]</c>. Drawn as the dialog's own <see cref="UiEditorDialog.Heading" />
///     is — a large second-level <see cref="UiHeading" />, six steps above the form and clear of the dialog's cross.
/// </summary>
/// <remarks>
///     <para>
///     Inside a <c>Ui.EditorDialog.In("edit")</c> it is the dialog's name for a screen reader: its id is
///     <c>ui-editor-dialog-edit-heading</c>, which the dialog's <c>aria-labelledby</c> names. Anywhere else it is the same
///     heading with no id. No text, or an empty one, draws nothing.
///     </para>
///     <para>
///     Not a Flux component: an addition the owner approved (2026-11-30), so an app that titles the dialog from its form
///     need not copy the classes the dialog's own heading uses.
///     </para>
/// </remarks>
public sealed partial class UiEditorDialogHeading : Component
{
    private string? _text;

    /// <summary>Classes for the heading, added to its own.</summary>
    public string? Class { get; set; }

    /// <summary>What the heading says: <c>Ui.EditorDialogHeading["Edit driver"]</c>.</summary>
    /// <param name="text">The heading's text; <see langword="null" /> or empty draws nothing.</param>
    public UiEditorDialogHeading this[string? text]
    {
        get
        {
            _text = text;
            return this;
        }
    }

    /// <summary>The id a dialog's heading has, which the dialog's <c>aria-labelledby</c> names.</summary>
    internal static string IdIn(string key) => "ui-editor-dialog-" + key + "-heading";

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (string.IsNullOrEmpty(_text))
        {
            return null;
        }

        var id = Context.Get<IOperationFormHost>() is UiEditorDialog dialog ? IdIn(dialog.In) : null;
        return Ui.Heading.Id(id).Level(2).Lg.Class("mb-6 pe-8", Class)[_text];
    }
}
