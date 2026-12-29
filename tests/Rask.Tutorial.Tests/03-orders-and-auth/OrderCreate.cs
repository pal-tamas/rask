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

    private Query<List<ProductRead>> Products => Query(() => Product.OrderBy(p => p.Name));

    protected override string? PageTitle => "New order";

    protected override Component? Render()
    {
        var products = (Products.Data ?? []).Select(p => new Ui.Choice<ProductId>(p.Id, p.Name.Value)).ToList();

        return Ui.Dialog[
            Ui.Heading["New order"],
            Ui.Form.Model(Model).OnSubmit(r => Order.Create(r))[r => [
                Ui.Field.Bind(() => r.Customer).Label("Customer's email"),
                Ui.Field.Bind(() => r.ShipTo.Street).Label("Street"),
                Ui.Field.Bind(() => r.ShipTo.City).Label("City"),
                Ui.Field.Bind(() => r.ShipTo.PostCode).Label("Post code"),
                Div[r.Lines.Select((line, i) => Div.Key(i)[
                    Ui.Select.Bind(() => line.Product).Choices(products),
                    Ui.Field.Bind(() => line.Quantity).Label("Quantity"),
                    Ui.Button.OnClick(() => r.Lines.Remove(line))["Remove"]
                ])],
                Ui.Button.OnClick(() => r.Lines.Add(new()))["Add a line"],
                Ui.Button.Primary.Submit["Place the order"]
            ]]
        ];
    }
}
