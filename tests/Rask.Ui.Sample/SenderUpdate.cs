namespace Parcels;

// 1. With the app's own EditorSheet: the everyday form.
[Route("/senders/{Id}/update"), Over<SendersPage>]
public sealed partial class SenderUpdate : Component
{
    private Sender? _model;

    public int Id { get; set; }

    protected override Component? Render() =>
        EditorSheet.Model(_model ??= Senders.Edit(Id)).Heading(Words.Change).Back(Routes.SendersPage()).OnSubmit(r => Senders.Update(Id, r))[r => [
            Ui.Field.Bind(() => r.Name),
            Ui.Field.Bind(() => r.Email),
            Ui.Field.Bind(() => r.Town)[Ui.Combobox.Items(Town.Choices())],
            Ui.FieldGroup.Class("grid grid-cols-2")[
                Ui.Field.Bind(() => r.Size),
                Ui.Field.Bind(() => r.Weight)],
            Ui.Field.Bind(() => r.Pickup),
            Ui.Field.Bind(() => r.HandedIn),
            Ui.Field.Bind(() => r.Contract)[Ui.FieldDescription[Words.ContractHelp]],
            Ui.Field.Bind(() => r.Insured)[Ui.Switch]
        ]];
}
