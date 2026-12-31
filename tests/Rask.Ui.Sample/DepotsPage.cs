using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;

namespace Parcels;

/// <summary>A list whose filter in a sheet asks the same "Name" as the form that opens over it.</summary>
[Route("/depots")]
public sealed partial class DepotsPage : Component
{
    [QueryParam, Display(Name = "Name")] public string? Name { get; set; }
    [QueryParam, Display(Name = "Town")] public int? Town { get; set; }

    // The rows come after the first drawing, so the list is drawn again under the form.
    private Query<string[]> Rows => Query(async () =>
    {
        await Task.Delay(200);
        return (string[])["North", "South"];
    });

    protected override Component? Render() =>
        Main.Class("p-8")[
            H1["Depots"],
            Ul[(Rows.Data ?? []).Select(row => Li.Key(row)[row])],
            Filters[FilterBy.Bind(() => Name), FilterBy.Bind(() => Town).Items(new FiltersPage.Rows("Filtered"))],
            Ui.Button.Href(Routes.DepotUpdatePage(3))["Change"],
            Outlet
        ];
}

/// <summary>The form over the list.</summary>
[Route("/depots/{Id}/update"), Over<DepotsPage>]
public sealed partial class DepotUpdatePage : Component
{
    private Query<Depot> Model => Query(async () =>
    {
        await Task.Delay(50);
        return new Depot();
    });

    public int Id { get; set; }

    protected override Component? Render() =>
        Ui.Sheet[
            Ui.SheetHeader[Ui.SheetTitle["Change depot"]],
            Form.Model(Model).OnSubmit(static _ => Task.CompletedTask).Saved("The depot is saved.")[r => [
                Ui.FieldGroup[
                    Ui.Field.Bind(() => r.Name),
                    Ui.Field.Bind(() => r.Town)[Ui.Combobox.Items(new FiltersPage.Rows("Town"))]],
                Ui.SheetFooter[Ui.Button.Submit["Save"], Ui.SheetClose[Ui.Button.Outline["Cancel"]]]]]];

    private sealed class Depot
    {
        [Display(Description = "As it stands on the gate.")] public string Name { get; set; } = "";

        public int? Town { get; set; }
    }
}
