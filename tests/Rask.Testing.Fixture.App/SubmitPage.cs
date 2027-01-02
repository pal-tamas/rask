using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Testing.Fixture.App;

/// <summary>
///     One form, its save ending a way of its own per <see cref="How" />, for <c>page.Submit()</c> to wait on
///     (SubmitTests): <c>said</c> only redraws a line, <c>moves</c> goes to another page, <c>closes</c> closes the dialog
///     it is in, <c>refused</c> is refused by a field, <c>toast</c> says so in a toast, <c>fails</c> throws, and
///     <c>uploads</c> sends a file first.
/// </summary>
/// <remarks>The address needs a value, so a walk of the app's pages leaves it out.</remarks>
[Route("/submit/{How}")]
public sealed partial class SubmitPage : Component
{
    private Note _note = new();
    private string _said = "";
    private bool _open = true;

    /// <summary>How the save ends.</summary>
    public required string How { get; init; }

    protected override Component? Render() =>
        Div[
            How == "closes"
                ? Ui.Dialog.Open(_open).OnClose(() => _open = false)[Ui.DialogContent[Ui.DialogTitle["A note"], NoteForm()]]
                : NoteForm(),
            P.Id("said")[_said]
        ];

    private Component NoteForm() =>
        Form.Model(_note).OnSubmit(Save).Class("grid gap-4 max-w-sm")[
            How == "refused"
                ? Ui.Field[Ui.FieldLabel["Text"], Ui.Input.Bind(() => _note.Text).Validate(Filled)]
                : Ui.Field[Ui.FieldLabel["Text"], Ui.Input.Bind(() => _note.Text)],
            How == "uploads" ? Input.Of<string>().Type(InputType.File).Name("paper") : null,
            Ui.Button.Submit["Save"]
        ];

    private void Save(Note note)
    {
        switch (How)
        {
            case "moves":
                Routes.HomePage().Go();
                break;
            case "closes":
                _open = false;
                break;
            case "toast":
                Toast.Success($"Saved {note.Text}.");
                break;
            case "fails":
                throw new InvalidOperationException("The note could not be saved.");
        }

        _said = $"Saved {note.Text}.";
        _note = new();
    }

    private static IEnumerable<string> Filled(string? value) => string.IsNullOrWhiteSpace(value) ? ["Fill this in."] : [];

    /// <summary>What the form saves.</summary>
    public sealed class Note
    {
        public string Text { get; set; } = "";
    }
}
