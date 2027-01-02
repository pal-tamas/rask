namespace Parcels;

// The list's table with the app's own RowMenu: the page keeps no question of its own.
[Route("/senders-short")]
public sealed partial class SendersShortPage : Component
{
    protected override Component? Render() =>
        Main.Class("p-8")[
            Ui.Table[
                Ui.TableHeader[Ui.TableRow[Ui.TableHead[Words.Name], Ui.TableHead[Words.Town], Ui.TableHead]],
                Ui.TableBody[Senders.Find(null).Take(10).Select(s => Ui.TableRow.Key(s.Id)[
                    Ui.TableCell[s.Name],
                    Ui.TableCell[Town.NameOf(s.Town)],
                    Ui.TableCell.Class("text-end")[RowMenu.Row(s.Name).Edit(Routes.SenderUpdate(s.Id)).Remove(() => Senders.Delete(s.Id))]])]]];
}
