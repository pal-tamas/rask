/*
<page title="Ch 9 · Push" group="Tutorial" order="10"
      search="Tutorial: send Web Push notifications from .NET" files="NotifyMe ShippedNotice ShippedNoticeTests" />

A customer who asked for it hears on their phone that the order shipped, with the shop closed. The app sends it itself, with its
own keys.

## Asking

A browser asks its user for the permission, and only after a press.
*/

using System.Buffers.Text;
using Rask.WebPush;

namespace Shop.Features.Orders;

public sealed partial class NotifyMe : Component
{
    protected override Component? Render() => Ui.Button.OnClick(Subscribe)["Tell me when it ships"];

    private async Task Subscribe()
    {
        await using var worker = await Navigator.ServiceWorker.Ready;
        await using var subscription = await worker.PushManager.Subscribe(new()
        {
            UserVisibleOnly = true,
            ApplicationServerKey = Base64Url.DecodeFromChars(Push.PublicKey),
        });

        await Push.Subscribe(await subscription.ToJSON());
    }
}

/*
Put `NotifyMe` on `OrdersPage`. Each browser that says yes is kept with the user who is signed in there.
*/
