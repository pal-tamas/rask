/*
A new order has a row for each line. `r.Lines` is a list the form edits, and what an entry refuses about a line stands at that
line.
*/

using Microsoft.AspNetCore.Authorization;
using Shop.Features.Products;

namespace Shop.Features.Orders;

[Route("/orders/create"), Over<OrdersPage>, Authorize]
public sealed partial class OrderCreate : Component
{
    private readonly Order.CreateRequest Model = new();

    protected override string? PageTitle => "New order";

    protected override Component? Render() =>
        Ui.Dialog[
            Ui.DialogHeader[Ui.DialogTitle["New order"]],
            Form.Model(Model).OnSubmit(r => Order.Create(r))[r => [
                Ui.FieldGroup[
                    Ui.Field.Bind(() => r.Customer)[Ui.FieldLabel["Customer's email"]],
                    Ui.Field.Bind(() => r.ShipTo.Street),
                    Ui.Field.Bind(() => r.ShipTo.City),
                    Ui.Field.Bind(() => r.ShipTo.PostCode)[Ui.FieldLabel["Post code"]],
                    r.Lines.Select((line, i) => Ui.FieldSet.Key(i)[
                        Ui.Field.Bind(() => line.Product)[Ui.Combobox.Items(Product.Choices(p => p.Name))],
                        Ui.Field.Bind(() => line.Quantity),
                        Ui.Button.Ghost.OnClick(() => r.Lines.Remove(line))["Remove"]
                    ]),
                    Ui.Button.Outline.OnClick(() => r.Lines.Add(new()))["Add a line"],
                    Ui.Button.Submit["Place the order"]
                ]
            ]]
        ];
}
