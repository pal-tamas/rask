using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Values;
using Rask.Wire;

namespace Rask.WebPush;

/// <summary>
/// A browser that asked for push: one row per subscription, on the app's own database.
/// </summary>
/// <remarks>
/// A browser holds one subscription per service-worker registration and a person has several browsers, so
/// <see cref="UserId" /> is a grouping, not a key — <c>Push.Send(message).To(userId)</c> reaches every device
/// that signed in. The row is written by <see cref="Push.Subscribe" /> and the <c>/_rask/push/subscribe</c>
/// endpoint, marked <see cref="RefusedAt" /> when the push service says the subscription is gone
/// (<see cref="WebPushResult.ShouldDelete" />), and deleted — refused or past <see cref="ExpiresAt" /> — by its own
/// <c>b.Prune(…)</c>, <c>Prune:PushSubscriber</c>, daily at 03:00.
/// </remarks>
public sealed class PushSubscriber : Aggregate<Guid>, IInfrastructure
{
    /// <summary>When the row was added: stamped by Rask on save, or by this package where it writes the row itself.</summary>
    public Timestamp CreatedAt { get; private set; } = TimestampColumn.Unset;

    /// <summary>When the row last changed: stamped by Rask on every save that changes it.</summary>
    public Timestamp UpdatedAt { get; private set; } = TimestampColumn.Unset;

    /// <summary>The push service URL a message is POSTed to. Unique: a browser that subscribes again replaces its row.</summary>
    public string Endpoint { get; internal set; } = "";

    /// <summary>The browser's P-256 ECDH public key, base64url.</summary>
    public string P256dh { get; internal set; } = "";

    /// <summary>The browser's auth secret, base64url.</summary>
    public string Auth { get; internal set; } = "";

    /// <summary>The account that was signed in when the browser subscribed, when one was.</summary>
    public Guid? UserId { get; internal set; }

    /// <summary>The tenant that was in flight when the browser subscribed, when one was.</summary>
    public Guid? TenantId { get; private set; }

    /// <summary>When the push service will drop the subscription, when it said.</summary>
    public Timestamp? ExpiresAt { get; internal set; }

    /// <summary>
    /// When the push service refused this subscription (HTTP 404 or 410: the browser unsubscribed, or the app was
    /// uninstalled), or <see langword="null" /> while it is live. A refused one is never sent to again, and
    /// <c>Prune:PushSubscriber</c> deletes it; the browser subscribing again clears it.
    /// </summary>
    public Timestamp? RefusedAt { get; internal set; }

    /// <summary>The wire shape a sender encrypts for.</summary>
    public PushSubscription Subscription => new(Endpoint, P256dh, Auth);

    internal static PushSubscriber For(PushSubscription subscription, Guid? userId, DateTime now)
    {
        var subscriber = new PushSubscriber();
        subscriber.Renew(subscription, userId, now);
        return subscriber;
    }

    internal void Renew(PushSubscription subscription, Guid? userId, DateTime now)
    {
        Endpoint = subscription.Endpoint;
        P256dh = subscription.P256dh;
        Auth = subscription.Auth;
        UserId = userId;
        RefusedAt = null;
        ExpiresAt = subscription.ExpirationTime is { } ms
            ? Timestamp.At(DateTimeOffset.UnixEpoch.AddMilliseconds(ms))
            : null;

        // This battery can be pointed at any DbContext, Rask interceptors or not, so the row records its own
        // time and tenant rather than hoping something else will.
        var at = Timestamp.Create(now);
        if (TimestampColumn.IsUnset(CreatedAt))
        {
            CreatedAt = at;
        }

        UpdatedAt = at;
        TenantId = TenantInFlight.Key;
    }
}
