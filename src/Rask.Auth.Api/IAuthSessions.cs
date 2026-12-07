using System.Security.Claims;

namespace Rask.Auth;

/// <summary>Starts, resumes and ends <see cref="Session" /> rows, without naming the user or context type.</summary>
internal interface IAuthSessions
{
    /// <summary>Starts a session for <paramref name="userId" />, returning its id.</summary>
    Task<Guid> StartAsync(
        Guid userId, string? ipAddress, string? userAgent, bool persistent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a session only a bearer token carries, returning its id. It lasts <see cref="AuthOptions.BearerLifetime" />,
    /// as the token does (or until <see cref="AuthOptions.ExpireDailyAt" />, when that comes first), and using the token
    /// does not extend it.
    /// </summary>
    Task<Guid> StartForTokenAsync(
        Guid userId, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);

    /// <summary>
    /// The principal for a live session, freshly built from its user, or <see langword="null" /> when the session has
    /// ended, expired, or its user is gone.
    /// </summary>
    Task<ClaimsPrincipal?> ResumeAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// <see cref="ResumeAsync" /> for a request that carries a bearer token: the session is seen, but its expiry is not
    /// moved. A token lives as long as it was issued for, so the session it names has no reason to outlive it.
    /// </summary>
    Task<ClaimsPrincipal?> ResumeForTokenAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// What a live page asks before each event: <paramref name="held" /> itself while its session lives and its user's
    /// row still says what that principal was built from, a principal built anew when the row says otherwise, and
    /// <see langword="null" /> when the session has ended, expired, or its user is gone. The row is read every time.
    /// </summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="held">The principal the page holds.</param>
    /// <param name="used">
    /// Whether a reader's action is behind the question. Only then is the session marked as seen and its sliding expiry
    /// moved: a page that repaints by itself must not keep a session nobody uses alive.
    /// </param>
    /// <param name="cancellationToken">Cancels the read.</param>
    ValueTask<ClaimsPrincipal?> RevalidateAsync(
        Guid sessionId, ClaimsPrincipal held, bool used, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records <paramref name="tenant" /> as the tenant <paramref name="sessionId" /> acts in, or clears it with
    /// <see langword="null" />. False when the session has ended or expired.
    /// </summary>
    Task<bool> ActInTenantAsync(Guid sessionId, Guid? tenant, CancellationToken cancellationToken = default);

    /// <summary>Ends one session.</summary>
    Task EndAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Ends every session of <paramref name="userId" />, except <paramref name="except" />.</summary>
    Task<int> EndAllAsync(Guid userId, Guid? except = null, CancellationToken cancellationToken = default);
}
