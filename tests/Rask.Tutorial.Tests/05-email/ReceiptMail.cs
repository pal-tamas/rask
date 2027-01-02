/*
<page title="Ch 5 · Email" group="Tutorial" order="6"
      description="Send a receipt whose body is a C# component: the mail, the job that sends it once, the button that starts it, and a test with no mail server."
      search="Tutorial: send an email written as a C# component" files="ReceiptMail SendReceipt SendReceiptButton SendReceiptTests" />

The customer gets a receipt. Its body is written like a page, a job sends it, and a button starts the job.

## The mail
*/

namespace Shop.Features.Orders;

public sealed partial class ReceiptMail(OrderRead order) : Mail
{
    protected override string Subject => "Thank you for your order";

    protected override Component Body() =>
        Div[
            H1["Thank you for your order"],
            P[$"We are sending {order.Lines.Sum(l => l.Quantity.Value)} item(s) to {order.ShipTo.Street}, {order.ShipTo.City}."]
        ];
}

/*
Use plain tags in a mail: a mail program loads none of the app's styles.
*/
