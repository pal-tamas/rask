using Rask.Core.Forms;

namespace Parcels;

/// <summary>A form in each panel, written of shadcn's parts with no class for its layout: <c>/panels/sheet/few</c>, <c>/panels/dialog/many</c>.</summary>
[Route("/panels/{Panel}/{Parts}")]
public sealed partial class PanelsPage : Component
{
    private readonly Crate _crate = new();

    public string Panel { get; set; } = "";

    public string Parts { get; set; } = "";

    protected override Component? Render() => Panel switch
    {
        "dialog" => Ui.Dialog.OnClose(Close)[Ui.DialogContent[
            Ui.DialogHeader[Ui.DialogTitle["Crate"], Ui.DialogDescription["What it holds."]],
            Asked[r => [.. Inside(r), Ui.DialogFooter[Ui.DialogClose[Ui.Button.Outline["Cancel"]], Ui.Button.Submit["Save"]]]]]],
        "drawer" => Ui.Drawer.OnClose(Close)[Ui.DrawerContent[
            Ui.DrawerHeader[Ui.DrawerTitle["Crate"]],
            Asked[r => [.. Inside(r), Ui.DrawerFooter[Ui.Button.Submit["Save"], Ui.DrawerClose[Ui.Button.Outline["Cancel"]]]]]]],
        "bare" => Ui.Sheet.OnClose(Close)[Ui.SheetContent[
            Ui.SheetHeader[Ui.SheetTitle["Crate"]],
            Div.Id("bare").Class("px-4")[Enumerable.Range(1, 60).Select(n => P.Key(n)[$"Line {n}"])],
            Ui.SheetFooter[Ui.SheetClose[Ui.Button["Done"]]]]],
        _ => Ui.Sheet.OnClose(Close)[Ui.SheetContent[
            Ui.SheetHeader[Ui.SheetTitle["Crate"]],
            (Parts == "own" ? Asked.Class("gap-0 px-0") : Asked)[r => [.. Inside(r), Ui.SheetFooter[Ui.Button.Submit["Save"], Ui.SheetClose[Ui.Button.Outline["Cancel"]]]]]]],
    };

    private HTMLFormElement<Crate> Asked => Form.Model(_crate).OnSubmit(static _ => { }).Id("form");

    private Component?[] Inside(Crate r) => Parts != "many"
        ? [Ui.FieldGroup.Id("first")[Ui.Field.Bind(() => r.Name)]]
        :
        [
            Ui.FieldGroup.Id("first")[Ui.Field.Bind(() => r.Name), Ui.Field.Bind(() => r.Note)],
            Ui.Alert[Ui.AlertTitle["It is heavy."], Ui.AlertDescription["Two people carry it."]],
            Ui.FieldSet[Ui.FieldLegend["Size"], Ui.FieldGroup[Ui.Field.Bind(() => r.Width), Ui.Field.Bind(() => r.Height), Ui.Field.Bind(() => r.Depth)]],
            Ui.Table[Ui.TableBody[Enumerable.Range(1, 12).Select(n => Ui.TableRow.Key(n)[Ui.TableCell[$"Item {n}"], Ui.TableCell[n]])]],
            Ui.FieldGroup.Id("last")[Ui.Field.Bind(() => r.Colour), Ui.Field.Bind(() => r.Mark)],
        ];

    private static void Close() => Routes.SendersPage().Go();

    private sealed class Crate
    {
        public string Name { get; set; } = "";
        public string Note { get; set; } = "";
        public int Width { get; set; }
        public int Height { get; set; }
        public int Depth { get; set; }
        public string Colour { get; set; } = "";
        public string Mark { get; set; } = "";
    }
}
