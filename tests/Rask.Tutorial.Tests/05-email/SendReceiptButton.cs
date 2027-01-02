/*
## A button

`Jobs.Enqueue` stores the job and comes back, so nobody waits for the mail. Put `SendReceiptButton.Order(Id)` under the form in
`OrderShip`.
*/

namespace Shop.Features.Orders;

public sealed partial class SendReceiptButton : Component
{
    public required OrderId Order { get; set; }

    protected override Component? Render() => Ui.Button.OnClick(Send)["Send the receipt"];

    private async Task Send()
    {
        await Jobs.Enqueue(new SendReceipt(Order));
        Toast.Success("The receipt is on its way.");
    }
}
