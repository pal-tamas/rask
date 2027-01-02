<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.WebPush

Server-side Web Push for Rask: the browsers that subscribed, kept on the app's own database, and a send that reaches them — Push.Send(message) for everyone, .To(userId) for one person's devices — dropping subscriptions the push service says are gone. Signs VAPID (RFC 8292) and encrypts (RFC 8291 aes128gcm) with in-box System.Security.Cryptography, and maps the subscribe endpoints a WebAssembly client or SPA posts to. Push.Fake() for tests.

A notification to the browsers that asked for one, open or not. Your own server sends it with your own keys: no service to sign up for and nothing to install.

```csharp
using System.Buffers.Text;
using Rask.WebPush;

public sealed partial class NotifyMe : Component
{
    protected override Component? Render() => Button.OnClick(Subscribe)["Tell me about my orders"];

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
```

From a job or an event:

```csharp
using Rask.WebPush;

var customer = Guid.NewGuid();
await Push.Send(WebPushMessage.Text("Your order shipped", "#1042 is on its way", "/orders/1042")).To(customer);
await Push.Send(WebPushMessage.Text("We are open again"));
```

A browser asks its user for the permission only after a press, so subscribe from a button. Each browser is a row of the signed-in user, and `.To(userId)` reaches all of theirs. One that has gone away is forgotten by itself.

## Keys

`rask new` writes a pair for development into `appsettings.Development.json`, outside the repository. Production has its own, made once with `VapidKeys.Generate()` and set in the environment, with an address in `Subject` where the push service can reach you. Until then a send reaches nobody and the log says so.

A WebAssembly page or a script of yours posts what `subscription.toJSON()` answers to `/_rask/push/subscribe`, and reads the key at `/_rask/push/key`. A visitor may subscribe too, unless `RequireUser` is on.

In a test, `using var push = Push.Fake();` keeps what is sent: `push.Sent().To(user).WithTitle("Order shipped").Once()`.

## The common mistake

A new pair at each start or deploy. Every subscription belongs to the key it was made with, and all of them would be lost.

## `Push`

| | |
|---|---|
| `Push.Send(WebPushMessage message)` | Sends to every subscriber — or, with `To`, to one user's browsers. Awaiting it returns how many were delivered. |
| `Push.Send(PushSubscription subscription, WebPushMessage message)` | Sends to one subscription and reports how the push service answered. |
| `Push.Subscribe(PushSubscription subscription)` | Keeps a browser's subscription for the signed-in user. On the server host this is the line after MDN's `PushManager.Subscribe`. |
| `Push.Unsubscribe(string endpoint)` | Forgets a browser's subscription. |
| `Push.Release(string endpoint)` | Lets go of a browser's subscription as its user signs out: call it before the sign-out, while that user is still current. The row becomes a visitor's, and the next user to sign in on the browser claims it. |
| `Push.PublicKey` | The VAPID public key a browser subscribes with, or `null` until a key pair is configured. |

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Push__DefaultLifetime`.

| `Rask:Push` | Default | |
|---|---|---|
| `VapidKeys` |  | The application-server key pair — required. Generate it once with `Generate` and load it from configuration or secrets; generating a fresh pair at startup would unsubscribe every user on every deploy. |
| `Subject` |  | How a push service reaches you if your traffic causes it problems — required, and it must be a `mailto:` address or an `https:` URL. Point it at something a person actually reads: the alternative to being contacted is being blocked. |
| `DefaultLifetime` | `12:00:00` | How long a push service holds a message for an offline device when the message itself sets no TTL. |
| `SendTimeout` | `00:00:10` | How long one send waits on a push service before it is given up on. |
| `MaxAnonymousSubscribers` | `10000` | The most subscriptions the table holds for visitors who are not signed in. The subscribe endpoint is open to anyone and every new endpoint is a row in the app's own database, so past this a signed-out subscribe answers 429. A signed-in user's subscriptions are not counted. |
| `RequireUser` | `false` | Whether subscribing needs a signed-in user. Turn it on in an app that only ever pushes to its users: the subscribe endpoint then answers 401 to anyone else and no anonymous row is ever written. |

## Install

```sh
dotnet add package Rask.WebPush
```

The whole guide: https://rask.sh/docs/webpush/
