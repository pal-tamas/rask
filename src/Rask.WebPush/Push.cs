using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Rask.Wire;

namespace Rask.WebPush;

/// <summary>
///     A notification to the browsers that asked for one, open or not. Your own server sends it with your own keys: no service to sign up
///     for and nothing to install.
/// </summary>
/// <remarks>
///     <para>
///         A browser asks its user for the permission only after a press, so subscribe from a button. Each browser is a row of the
///         signed-in user, and <c>.To(userId)</c> reaches all of theirs. One that has gone away is forgotten by itself.
///     </para>
///     <para><b>Keys</b></para>
///     <para>
///         <c>rask new</c> writes a pair for development into <c>appsettings.Development.json</c>, outside the repository. Production has
///         its own, made once with <c>VapidKeys.Generate()</c> and set in the environment, with an address in <c>Subject</c> where the
///         push service can reach you. Until then a send reaches nobody and the log says so.
///     </para>
///     <para>
///         A WebAssembly page or a script of yours posts what <c>subscription.toJSON()</c> answers to <c>/_rask/push/subscribe</c>, and
///         reads the key at <c>/_rask/push/key</c>. A visitor may subscribe too, unless <c>RequireUser</c> is on.
///     </para>
///     <para>
///         In a test, <c>using var push = Push.Fake();</c> keeps what is sent:
///         <c>push.Sent().To(user).WithTitle("Order shipped").Once()</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A new pair at each start or deploy. Every subscription belongs to the key it was made with, and all of them would be lost.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using System.Buffers.Text;
/// using Rask.WebPush;
///
/// public sealed partial class NotifyMe : Component
/// {
///     protected override Component? Render() => Button.OnClick(Subscribe)["Tell me about my orders"];
///
///     private async Task Subscribe()
///     {
///         await using var worker = await Navigator.ServiceWorker.Ready;
///         await using var subscription = await worker.PushManager.Subscribe(new()
///         {
///             UserVisibleOnly = true,
///             ApplicationServerKey = Base64Url.DecodeFromChars(Push.PublicKey),
///         });
///
///         await Push.Subscribe(await subscription.ToJSON());
///     }
/// }
///     ]]></code>
///     <para>From a job or an event:</para>
///     <code><![CDATA[
/// using Rask.WebPush;
///
/// var customer = Guid.NewGuid();
/// await Push.Send(WebPushMessage.Text("Your order shipped", "#1042 is on its way", "/orders/1042")).To(customer);
/// await Push.Send(WebPushMessage.Text("We are open again"));
///     ]]></code>
/// </example>
/// <page address="webpush" title="Push notifications" group="Realtime" order="1" steps="none" members="Push" search="Web Push notifications from .NET, on your own keys" />
public static class Push
{
    /// <summary>Sends to every subscriber — or, with <see cref="Pushing.To" />, to one user's browsers. Awaiting it returns how many were delivered.</summary>
    public static Pushing Send(WebPushMessage message, CancellationToken cancellationToken = default) =>
        new(null, message ?? throw new ArgumentNullException(nameof(message)), null, cancellationToken);

    /// <summary>Sends to one subscription and reports how the push service answered.</summary>
    public static Task<WebPushResult> Send(
        PushSubscription subscription, WebPushMessage message, CancellationToken cancellationToken = default) =>
        Resolve().Send(subscription, message, Ambient.Or(cancellationToken));

    /// <summary>Keeps a browser's subscription for the signed-in user. On the server host this is the line after MDN's <c>PushManager.Subscribe</c>.</summary>
    public static Task<PushSubscriber> Subscribe(PushSubscription subscription, CancellationToken cancellationToken = default) =>
        Resolve().Subscribe(subscription, Ambient.Or(cancellationToken));

    /// <summary>Forgets a browser's subscription.</summary>
    public static Task<bool> Unsubscribe(string endpoint, CancellationToken cancellationToken = default) =>
        Resolve().Unsubscribe(endpoint, Ambient.Or(cancellationToken));

    /// <summary>
    ///     Lets go of a browser's subscription as its user signs out: call it before the sign-out, while that user is
    ///     still current. The row becomes a visitor's, and the next user to sign in on the browser claims it.
    /// </summary>
    public static Task<bool> Release(string endpoint, CancellationToken cancellationToken = default) =>
        Resolve().Release(endpoint, Ambient.Or(cancellationToken));

    /// <summary>The VAPID public key a browser subscribes with, or <see langword="null" /> until a key pair is configured.</summary>
    public static string? PublicKey => Resolve().PublicKey;

    /// <summary>Whether the battery is registered. Hidden: an app should not branch on it — a call with nothing registered throws and names the fix.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool IsOn =>
        Faked.Value is not null || Ambient.Services?.GetService<IPush>() is not null;

    internal static readonly AsyncLocal<IPush?> Faked = new();

    internal static IPush Resolve()
    {
        if (Faked.Value is { } fake)
        {
            return fake;
        }

        return Ambient.Reach<IPush>("Push", "Program.cs says c.Data.Off()", "AddRaskWebPush<AppDbContext>()");
    }
}
