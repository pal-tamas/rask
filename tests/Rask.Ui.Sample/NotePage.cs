namespace Parcels;

/// <summary>A form of shadcn's parts and nothing said of waiting or of leaving: its Save takes until the picks are answered (PickAnswers).</summary>
[Route("/note")]
public sealed partial class NotePage : Component
{
    private readonly Note _note = new();
    private int _saves;

    protected override Component? Render() =>
        Main.Class("p-8")[
            // What a waiting button is compared with: shadcn's own example of one.
            Ui.Button.Id("as-shadcn").Disabled(true)[Ui.Spinner, "Save"],
            Ui.Sheet.OnClose(() => Routes.SendersPage().Go())[Ui.SheetContent[
                Ui.SheetHeader[Ui.SheetTitle["Note"]],
                P.Id("saves")[$"{_saves} saved"],
                Form.Model(_note).OnSubmit(Save)[r => [
                    Ui.FieldGroup[Ui.Field.Bind(() => r.Text)],
                    Ui.SheetFooter[
                        Ui.Button.Submit["Save"],
                        Ui.SheetClose[Ui.Button.Outline["Cancel"]]]]]]]
        ];

    private async Task Save()
    {
        await PickAnswers.Next;
        _saves++;
    }

    private sealed class Note
    {
        public string Text { get; set; } = "";
    }
}
