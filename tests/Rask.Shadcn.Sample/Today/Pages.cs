namespace Parcels;

public sealed partial class App : Component
{
    protected override Component? HeadAssets => [Title["Parcels"], Meta.Name("viewport").Content("width=device-width, initial-scale=1")];

    protected override Component? Render() => [Router, Ui.ConfirmLeave.Stay(Words.Stay).Leave(Words.Leave), Ui.Confirm];
}

[Route("/senders")]
public sealed partial class SendersPage : Component
{
    private const int PageSize = 10;
    private string _typed = "";
    private int _page = 1;

    protected override Component? Render()
    {
        var found = Senders.Find(_typed);
        return Main.Class("mx-auto flex max-w-5xl flex-col gap-4 p-4 md:p-8")[
            Ui.Heading.Level(1).Xl[Words.Senders],
            Div.Class("flex gap-2")[
                Ui.Input.Value(_typed).OnChange(typed => _typed = typed).Id("search").Placeholder(Words.Search).Class("max-w-xs"),
                Ui.Button.Primary.Icon(Ui.IconName.Plus).Class("ms-auto")[Words.Added]],
            Ui.Table[
                Ui.TableColumns[
                    Ui.TableColumn[Words.Name], Ui.TableColumn.Class("max-sm:hidden")[Words.Town], Ui.TableColumn[Words.Size], Ui.TableColumn.Class("max-sm:hidden")[Words.Pickup], Ui.TableColumn[""]],
                Ui.TableRows[found.Skip((_page - 1) * PageSize).Take(PageSize).Select(s => Ui.TableRow.Key(s.Id)[
                    Ui.TableCell.Strong[s.Name],
                    Ui.TableCell.Class("max-sm:hidden")[Town.NameOf(s.Town)],
                    Ui.TableCell[s.Size switch { ParcelSize.Small => Words.Small, ParcelSize.Large => Words.Large, _ => Words.Medium }],
                    Ui.TableCell.Class("max-sm:hidden")[s.Pickup.ToString("d")],
                    Ui.TableCell.Class("text-end")[
                        Ui.Dropdown[
                            Ui.Button.Ghost.Sm.Icon(Ui.IconName.EllipsisHorizontal).AriaLabel(Words.Actions + ": " + s.Name),
                            Ui.Menu[
                                Ui.MenuItem.Icon(Ui.IconName.PencilSquare).Href(Routes.SenderUpdate(s.Id))[Words.Edit],
                                Ui.MenuSeparator,
                                Ui.MenuItem.Danger.Icon(Ui.IconName.Trash).Confirm(Words.RemoveHelp, heading: Words.RemoveHeading).OnClick(() => Senders.Delete(s.Id))[Words.Remove]]]]])]]
        ];
    }
}

[Route("/senders/{Id}/update"), Over<SendersPage>]
public sealed partial class SenderUpdate : Component
{
    private Sender? _model;

    public int Id { get; set; }

    protected override Component? Render() =>
        Ui.Dialog.Flyout().OnClose(Close).Heading(Words.Change)[
            Ui.Form.Model(_model ??= Senders.Edit(Id)).Class("space-y-6").OnSubmit(Save)[r => [
                Ui.Field[Ui.Label.Badge("Required")[Words.Name], Ui.Input.Bind(() => r.Name).ShowValidation(false), Ui.Error],
                Ui.Field[Ui.Label[Words.Email], Ui.Input.Bind(() => r.Email).ShowValidation(false), Ui.Error],
                Ui.Field[Ui.Label.Badge("Required")[Words.Town], Ui.Select.Bind(() => r.Town).Choices(Town.Choices()).ShowValidation(false), Ui.Error],
                Div.Class("grid grid-cols-2 gap-4")[
                    Ui.Field[Ui.Label[Words.Size], Ui.Select.Bind(() => r.Size).ShowValidation(false), Ui.Error],
                    Ui.Field[Ui.Label[Words.Weight], Ui.Input.Bind(() => r.Weight).ShowValidation(false), Ui.Error]],
                Ui.Field[Ui.Label[Words.Pickup], Ui.DatePicker.Bind(() => r.Pickup).ShowValidation(false), Ui.Error],
                Ui.Field[Ui.Label[Words.HandedIn], Ui.DayAndTime.Bind(() => r.HandedIn).ShowValidation(false), Ui.Error],
                Ui.Field[Ui.Label[Words.Contract], Ui.Input.Bind(() => r.Contract).ShowValidation(false), Ui.Description[Words.ContractHelp], Ui.Error],
                Ui.Switch.Bind(() => r.Insured).Label(Words.Insured).Description(Words.InsuredHelp),
                Ui.FormButtons.Back(Routes.SendersPage()).Cancel(Words.Cancel).Save(Words.Save)
            ]]
        ];

    private async Task Save(Sender sender)
    {
        await Senders.Update(Id, sender);
        Close();
    }

    private static void Close() => Routes.SendersPage().Go();
}
