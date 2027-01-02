/*
## Its pages

`[Authorize]` on a page sends a visitor who is not signed in to `/login` and brings them back afterwards.
*/

using Microsoft.AspNetCore.Authorization;

namespace Shop.Features.Orders;

[Route("/orders"), Authorize]
public sealed partial class OrdersPage : Component
{
    private Query<List<OrderRead>> Orders => Query(() => Order.OrderByDescending(o => o.CreatedAt).Take(100));

    protected override string? PageTitle => "Orders";

    protected override Component? Render() =>
    [
        H1["Orders"],
        Ui.Button.Href(Routes.OrderCreate())["New order"],
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[
                Ui.TableHead["Customer"],
                Ui.TableHead["City"],
                Ui.TableHead["Placed"],
                Ui.TableHead
            ]],
            Ui.TableBody[
                (Orders.Data ?? []).Select(o => Ui.TableRow.Key(o.Id)[
                    Ui.TableCell[o.Customer],
                    Ui.TableCell[o.ShipTo.City],
                    Ui.TableCell[o.CreatedAt],
                    Ui.TableCell[
                        o.Status == OrderStatus.Shipped
                            ? $"Shipped, {o.Tracking}"
                            : Authorize<Order>(nameof(Order.Ship))[Ui.Button.Outline.Sm.Href(Routes.OrderShip(o.Id))["Ship"]]
                    ]
                ])
            ]
        ]
    ];
}

/*
`Authorize<Order>(nameof(Order.Ship))[…]` shows the button to whoever `Ship` itself would let through, so what a page offers and
what the order refuses cannot disagree.
*/
