namespace Parcels;

[Route("/senders")]
public sealed partial class SendersPage : Component
{
    private const int PageSize = 10;
    private string _typed = "";
    private int _page = 1;
    private Stored? _removing;

    protected override Component? Render()
    {
        var found = Senders.Find(_typed);
        var pages = Math.Max(1, (found.Count + PageSize - 1) / PageSize);
        _page = Math.Min(_page, pages);
        return Main.Class("mx-auto flex max-w-5xl flex-col gap-4 p-4 md:p-8")[
            H1.Class("text-xl font-semibold")[Words.Senders],
            Div.Class("flex gap-2")[
                Ui.Input.Value(_typed).OnChange(typed => _typed = typed).Id("search").Placeholder(Words.Search).Class("max-w-xs"),
                Ui.Button.Class("ms-auto")[Lucide.Plus, Words.Added]],
            found.Count == 0
                ? Ui.Empty[Ui.EmptyHeader[Ui.EmptyMedia.Icon[Lucide.Search], Ui.EmptyTitle[Words.NoneHeading], Ui.EmptyDescription[Words.NoneHelp]]]
                : Ui.Table[
                    Ui.TableHeader[Ui.TableRow[
                        Ui.TableHead[Words.Name], Ui.TableHead.Class("max-sm:hidden")[Words.Town], Ui.TableHead[Words.Size], Ui.TableHead.Class("max-sm:hidden")[Words.Pickup], Ui.TableHead]],
                    Ui.TableBody[found.Skip((_page - 1) * PageSize).Take(PageSize).Select(s => Ui.TableRow.Key(s.Id)[
                        Ui.TableCell.Class("font-medium")[s.Name],
                        Ui.TableCell.Class("max-sm:hidden")[Town.NameOf(s.Town)],
                        Ui.TableCell[s.Size switch { ParcelSize.Small => Words.Small, ParcelSize.Large => Words.Large, _ => Words.Medium }],
                        Ui.TableCell.Class("max-sm:hidden")[s.Pickup.ToString("d")],
                        Ui.TableCell.Class("text-end")[
                            Ui.DropdownMenu[
                                Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Aria("label", Words.Actions + ": " + s.Name)[Lucide.Ellipsis]],
                                Ui.DropdownMenuContent.Align(Ui.Align.End)[
                                    Ui.DropdownMenuItem.Href(Routes.SenderUpdate(s.Id))[Lucide.Pencil, Words.Edit],
                                    Ui.DropdownMenuSeparator,
                                    Ui.DropdownMenuItem.Destructive.OnClick(() => _removing = s)[Lucide.Trash2, Words.Remove]]]]])]],
            Ui.Pagination[
                Ui.PaginationContent[
                    Ui.PaginationItem[Ui.Button.Ghost.Disabled(_page == 1).OnClick(() => _page--)[Lucide.ChevronLeft, Words.Previous]],
                    Enumerable.Range(1, pages).Select(n => Ui.PaginationItem.Key(n)[
                        Ui.Button.Icon.Variant(n == _page ? Ui.ButtonVariant.Outline : Ui.ButtonVariant.Ghost).Aria("current", n == _page ? "page" : null).OnClick(() => _page = n)[n]]),
                    Ui.PaginationItem[Ui.Button.Ghost.Disabled(_page == pages).OnClick(() => _page++)[Words.Next, Lucide.ChevronRight]]]],
            Ui.AlertDialog.Open(_removing is not null).OnClose(() => _removing = null)[
                Ui.AlertDialogHeader[
                    Ui.AlertDialogTitle[Words.RemoveHeading],
                    Ui.AlertDialogDescription[_removing?.Name, " – ", Words.RemoveHelp]],
                Ui.AlertDialogFooter[
                    Ui.AlertDialogCancel[Words.Cancel],
                    Ui.AlertDialogAction.Destructive.OnClick(Remove)[Words.Remove]]]
        ];
    }

    private void Remove()
    {
        if (_removing is { } gone)
        {
            Senders.Delete(gone.Id);
        }
    }
}
