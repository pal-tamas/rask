using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Forms;
using Rask.Core.Routing;
using Ui = Rask.Ui;

namespace Rask.Testing.Fixture.App;

/// <summary>A form and a list drawn with <c>Rask.Ui</c>, for the helpers of <c>Rask.Testing.Playwright</c> to drive (KitTests).</summary>
[Route("/kit/{All}")]
public sealed partial class KitPage : Component
{
    private static readonly ChoiceRow<int>[] _depots = [new(1, "North depot"), new(2, "South depot"), new(3, "Harbour")];

    private readonly List<string> _parcels = ["Ann", "Bob"];
    private Order _order = new();
    private string? _asked;
    private string _said = "";

    /// <summary>Any word: the address needs a value, so a walk of the app's pages leaves it out.</summary>
    public required string All { get; init; }

    protected override Component? Render() =>
        Div[
            Form.Model(_order).OnSubmit(Save)[
                Ui.Field.Bind(() => _order.Name)[Ui.Input.Bind(() => _order.Name).Validate(Filled)],
                Ui.Field.Bind(() => _order.Size),
                Ui.Field.Bind(() => _order.Depot)[Ui.Combobox.Items(_depots)],
                Ui.Button.Submit["Save"]
            ],
            Ui.Table[Ui.TableBody[_parcels.Select(name => Ui.TableRow.Key(name)[
                Ui.TableCell[name],
                Ui.TableCell[Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[Ui.Button.Ghost["…"]],
                    Ui.DropdownMenuContent[
                        Ui.DropdownMenuItem.Key("edit").OnClick(() => _said = $"Editing {name}.")["Edit"],
                        Ui.DropdownMenuItem.Key("remove").OnClick(() => _asked = name)["Delete"]]]]])]],
            _asked is not { } asked ? null : Ui.AlertDialog.OnClose(() => _asked = null)[
                Ui.AlertDialogTitle["Delete it?"],
                Ui.AlertDialogCancel["No"],
                Ui.AlertDialogAction.OnClick(() => _parcels.Remove(asked))["Yes"]],
            P.Id("said")[_said]
        ];

    private void Save(Order order) => _said = $"{order.Name}, {order.Size}, {order.Depot}";

    private static IEnumerable<string> Filled(string? value) => string.IsNullOrWhiteSpace(value) ? ["Fill this in."] : [];

    /// <summary>What the form saves.</summary>
    public sealed class Order
    {
        public string Name { get; set; } = "";

        public ParcelSize Size { get; set; }

        public int? Depot { get; set; }
    }

    /// <summary>How big a parcel is.</summary>
    public enum ParcelSize
    {
        Small,
        Large,
    }
}
