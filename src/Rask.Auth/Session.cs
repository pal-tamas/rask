using Microsoft.EntityFrameworkCore;
using Rask.Data;
using Rask.Values;

namespace Rask.Auth;

/// <summary>
/// One signed-in device: the row a sign-in cookie points at.
/// </summary>
/// <remarks>
/// <para>
/// The cookie carries only this row's id, signed. Every request and every live-socket attach loads the row, so ending a
/// session is deleting it: signing out, <c>IAuth.SignOutOtherDevicesAsync</c>, and a password reset all take effect on the
/// device's next request instead of when its cookie happens to expire.
/// </para>
/// <para>
/// Read it like any aggregate to list a user's devices: <c>await Session.Where(s =&gt; s.UserId == id)</c>. Rask.Auth
/// creates and ends sessions; an app does not.
/// </para>
/// </remarks>
public sealed class Session : Aggregate<Guid>, ISoftDeletes, IInfrastructure
{
    /// <summary>When the row was added: stamped by Rask on save, through its backing field.</summary>
    public Timestamp CreatedAt { get; } = TimestampColumn.Unset;

    /// <summary>When the row last changed: stamped by Rask on every save that changes it.</summary>
    public Timestamp UpdatedAt { get; } = TimestampColumn.Unset;

    /// <summary>The signed-in user.</summary>
    public Guid UserId { get; private set; }

    /// <summary>The address the sign-in came from, when it was known.</summary>
    public string? IpAddress { get; private set; }

    /// <summary>The browser's user-agent string at sign-in, when it sent one.</summary>
    public string? UserAgent { get; private set; }

    /// <summary>When this device was last seen, to the minute.</summary>
    public Timestamp LastSeenAt { get; private set; }

    /// <summary>
    /// When the session ends unless it is used again first — and at the latest at <c>AuthOptions.ExpireDailyAt</c>, when set.
    /// </summary>
    public Timestamp ExpiresAt { get; private set; }

    /// <summary>Whether the sign-in asked to be remembered, so the cookie outlives the browser.</summary>
    public bool Persistent { get; private set; }

    /// <summary>
    /// The tenant an administrator chose to act in on this device (<c>IAuth.ActInTenant</c>), or <see langword="null" />.
    /// </summary>
    /// <remarks>
    /// Kept on the session rather than on the user, so it lasts exactly as long as this sign-in: a reconnect resumes it,
    /// another device chooses for itself, and signing out ends it with the row. It reaches the principal as the
    /// <c>rask:tenant</c> claim only while the user may still choose (<c>AuthOptions.ActInTenantRole</c>) and belongs
    /// to no tenant of their own.
    /// </remarks>
    public Guid? ActingInTenant { get; private set; }

    /// <summary>The longest a user agent is kept, in characters.</summary>
    internal const int UserAgentLength = 512;

    /// <summary>The longest an address is kept, in characters.</summary>
    internal const int IpAddressLength = 64;

    // A session's row is written at most once a minute, so an active page does not turn every request into a write.
    internal static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);

    internal static Session Start(
        Guid userId, string? ipAddress, string? userAgent, bool persistent, Timestamp now, Timestamp expiresAt)
    {
        var session = new Session
        {
            UserId = userId,
            IpAddress = Truncate(ipAddress, IpAddressLength),
            UserAgent = Truncate(userAgent, UserAgentLength),
            Persistent = persistent,
            LastSeenAt = now,
            ExpiresAt = expiresAt,
        };

        session.Raise(new SignedIn(userId, session.Id));
        return session;
    }

    internal void ActIn(Guid? tenant) => ActingInTenant = tenant;

    internal void End(Timestamp now)
    {
        ExpiresAt = now;
        Raise(new SignedOut(UserId, Id));
    }

    /// <summary>Ends every session of <paramref name="userId" /> but <paramref name="except" /> on <paramref name="db" />, for its next save.</summary>
    internal static async Task<int> EndAll(DbContext db, Guid userId, Guid? except, Timestamp now, CancellationToken cancellationToken)
    {
        var sessions = await db.Set<Session>()
            .Where(s => s.UserId == userId && s.Id != except)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var session in sessions)
        {
            session.End(now);
            db.Remove(session);
        }

        return sessions.Count;
    }

    private static string? Truncate(string? value, int length) =>
        value is null || value.Length <= length ? value : value[..length];
}
