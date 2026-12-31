namespace Shop.Features.Notes;

[Route("/notes")]
public sealed partial class NotesPage : Component
{
    private readonly Note.CreateRequest Model = new();

    private Query<List<NoteRead>> Notes => Query(() => Note.OrderByDescending(n => n.CreatedAt).Take(50));

    protected override Component? Render() =>
    [
        H1["Notes"],
        Form.Model(Model).OnSubmit(r => Note.Create(r))[r => [
            Ui.Field.Bind(() => r.Text)[Ui.FieldLabel["Note"]],
            Ui.Button.Submit["Add"]
        ]],
        Ul[(Notes.Data ?? []).Select(n => Li.Key(n.Id)[n.Text, Ui.Button.Ghost.OnClick(() => Note.Delete(n.Id))["Delete"]])]
    ];
}
