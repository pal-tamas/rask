/*
Every step of an aggregate has a request of its own to fill in. This form is over `Order.ShipRequest`.
*/

using Microsoft.AspNetCore.Authorization;

namespace Shop.Features.Orders;

[Route("/orders/{Id}/ship"), Over<OrdersPage>, Authorize]
public sealed partial class OrderShip : Component
{
    public OrderId Id { get; set; }

    private Query<Order.ShipRequest> Model => Query(() => Order.ShipRequest.Of(Id));

    protected override string? PageTitle => "Ship order";

    protected override Component? Render() =>
        Ui.Dialog[
            Ui.DialogHeader[Ui.DialogTitle["Ship order"]],
            Form.Model(Model).OnSubmit(r => Order.Ship(Id, r))[r => [
                Ui.FieldGroup[
                    Ui.Field.Bind(() => r.Tracking)[Ui.FieldLabel["Tracking number"]],
                    Ui.Button.Submit["Ship it"]
                ]
            ]]
        ];
}

/*
```bash
rask db add AddOrder
```
*/
