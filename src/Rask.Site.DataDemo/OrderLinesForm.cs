using Rask.Core.Forms;

namespace Rask.Site.DataDemo;

/// <summary>
///     The order's form: <c>Order.ChangeCustomerRequest</c>, read from the stored order, its lines drawn by hand. An order
///     has a lifecycle, so it has verbs and no Update: AddLine, ChangeLine and RemoveLine write its lines, and the request
///     of another operation holds them as <c>Lines</c>. <c>Order.ChangeCustomer(id, r)</c> sets the rows against the lines
///     the order holds — one marked removed is RemoveLine, then a new row AddLine, then a changed one ChangeLine — all saved
///     with the customer, in one transaction. A verb's refusal is told under the row's own control; a stored line's
///     product, which ChangeLine does not take, is read-only by itself; once shipped, every verb refuses. Ship's request
///     never touches the lines, and calls no verb.
/// </summary>
public sealed partial class OrderLinesForm : Component
{
    /// <summary>The order.</summary>
    public Guid OrderId { get; set; }

    /// <summary>Placed or shipped, as last read.</summary>
    public OrderStatus Status { get; set; }

    private Query<Order.ChangeCustomerRequest> Model => Query(() => Order.ChangeCustomerRequest.Of(OrderId));

    private Query<Order.ShipRequest> Shipping => Query(() => Order.ShipRequest.Of(OrderId));

    /// <inheritdoc />
    protected override Component? Render() =>
        Section.Aria("label", "An order")[
            H2["An order"],
            P.Id("order-status")[Status.ToString()],
            Ui.Form.Model(Model).OnSubmit(r => Order.ChangeCustomer(OrderId, r))[r => [
                // What is refused about the whole order (shipped, or no line left) is said here, not as a toast.
                Validation.Summary.Template(entries => Ul.Id("order-refused")[
                    entries.Where(e => e.Field.Length == 0).Select(e => Li.Key(e.Message)[e.Message])]),
                Ui.Input.Bind(() => r.Customer).Id("order-customer").Label("Customer"),
                ..r.Lines.Select(row => Div.Key(row).Class(row.IsRemoved ? "order-line removed" : "order-line")[
                    Ui.Input.Bind(() => row.Product).Attributes(("aria-label", "Product")),
                    Ui.Input.Bind(() => row.Quantity).Attributes(("aria-label", "Quantity")),
                    row.IsRemoved
                        ? Ui.Button.Ghost.Sm.Class("undo-line").OnClick(row.Undo)["Undo"]
                        : Ui.Button.Ghost.Sm.Class("remove-line").OnClick(row.Remove)["Remove"]
                ]),
                Ui.Button.Id("add-line").OnClick(r.Lines.Add)["Add a line"],
                Ui.Button.Primary.Id("save-order").Type(Ui.ButtonType.Submit)["Save the order"]
            ]],
            Ui.Form.Model(Shipping).OnSubmit(r => Order.Ship(OrderId, r))[_ => [
                Ui.Button.Id("ship-order").Type(Ui.ButtonType.Submit)["Ship"]
            ]]
        ];
}
