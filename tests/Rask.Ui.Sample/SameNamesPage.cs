using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;

namespace Parcels;

/// <summary>One word, "Name", asked three times on a page: by a filter in a sheet nobody has opened, and by the forms of a sender and of a depot.</summary>
[Route("/same-names")]
public sealed partial class SameNamesPage : Component
{
    private readonly Party _sender = new(), _depot = new();
    private bool _open;

    [QueryParam, Display(Name = "Name")] public string? Name { get; set; }
    [QueryParam] public int? Town { get; set; }

    protected override Component? Render() =>
        Main.Class("grid max-w-sm gap-6 p-8")[
            Ui.Sheet[
                Ui.SheetTrigger[Ui.Button.Outline["Filters"]],
                Ui.SheetContent[
                    Ui.SheetHeader[Ui.SheetTitle["Filters"]],
                    Ui.FieldGroup.Class("px-4")[
                        Ui.Field.Bind(() => Name),
                        Ui.Field[Ui.FieldLabel["Town"], Ui.Combobox.Bind(() => Town).Items(new FiltersPage.Rows("Filtered"))],
                        WeightFilter]]],
            Asked("sender", _sender),
            Ui.Button.OnClick(() => _open = true)["Open the depot"],
            _open ? Asked("depot", _depot) : null
        ];

    private static Component Asked(string id, Party party) =>
        Form.Model(party).OnSubmit(static _ => { }).Id(id)[r => [
            Ui.FieldGroup[
                Ui.Field.Bind(() => r.Name),
                Ui.Field[Ui.FieldLabel["Weight"], Input.Bind(() => r.Weight)],
                Ui.Field[Ui.FieldLabel["Town"], Ui.Combobox.Bind(() => r.Town).Items(new FiltersPage.Rows("Town"))],
                Ui.Button.Submit["Save"]]]];

    private sealed class Party
    {
        [Display(Description = "As it stands on the parcel.")] public string Name { get; set; } = "";

        public int? Town { get; set; }

        public string Weight { get; set; } = "";
    }
}

/// <summary>One written with the page's own input, in a part of the page that is not drawn again as the rest is.</summary>
public sealed partial class WeightFilter : Component
{
    public string Weight { get; set; } = "";

    protected override Component? Render() => Ui.Field[Ui.FieldLabel["Weight"], Input.Bind(() => Weight)];
}
