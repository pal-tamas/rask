namespace Parcels;

// 2. The same form with shadcn's elements alone.
[Route("/senders/{Id}/update-parts"), Over<SendersPage>]
public sealed partial class SenderUpdateParts : Component
{
    private Sender? _model;

    public int Id { get; set; }

    protected override Component? Render()
    {
        var r = _model ??= Senders.Edit(Id);
        return Ui.Sheet.OnClose(Close)[
            Ui.SheetHeader[Ui.SheetTitle[Words.Change]],
            Form.Model(r).ConfirmLeave(Words.LeaveHelp).OnSubmit(Save).Class("flex min-h-0 flex-1 flex-col")[
                Ui.FieldGroup.Class("min-h-0 flex-1 overflow-y-auto px-4")[
                    Ui.Field[Ui.FieldLabel[Words.Name], Ui.Input.Bind(() => r.Name)],
                    Ui.Field[Ui.FieldLabel[Words.Email], Ui.Input.Bind(() => r.Email)],
                    Ui.Field[Ui.FieldLabel[Words.Town], Ui.Combobox.Bind(() => r.Town).Items(Town.Choices())],
                    Ui.FieldGroup.Class("grid grid-cols-2")[
                        Ui.Field[Ui.FieldLabel[Words.Size], Ui.Select.Bind(() => r.Size)],
                        Ui.Field[Ui.FieldLabel[Words.Weight], Ui.Input.Bind(() => r.Weight)]],
                    Ui.Field[Ui.FieldLabel[Words.Pickup], Ui.Input.Bind(() => r.Pickup)],
                    Ui.Field[Ui.FieldLabel[Words.HandedIn], Ui.Input.Bind(() => r.HandedIn)],
                    Ui.Field[Ui.FieldLabel[Words.Contract], Ui.Input.Bind(() => r.Contract), Ui.FieldDescription[Words.ContractHelp]],
                    Ui.Field.Horizontal[Ui.Switch.Bind(() => r.Insured), Ui.FieldContent[Ui.FieldLabel[Words.Insured], Ui.FieldDescription[Words.InsuredHelp]]]],
                Ui.SheetFooter[
                    Ui.Button.Submit[Words.Save],
                    Ui.SheetClose[Ui.Button.Outline[Words.Cancel]]]
            ]
        ];
    }

    private async Task Save(Sender sender)
    {
        await Senders.Update(Id, sender);
        Close();
    }

    private static void Close() => Routes.SendersPage().Go();
}
