using System.Security.Claims;
using Rask.Auth;

namespace Rask.Server;

/// <summary>Where <c>MapRaskTenantChoice</c> answers, who may choose there, and where the choice is kept.</summary>
public sealed class TenantChoiceOptions
{
    /// <summary>The path the choice is posted to. <c>/api/tenant</c> by default.</summary>
    public string Path { get; set; } = "/api/tenant";

    /// <summary>
    /// The role that may choose a tenant to act in, asked of the signed-in user with <c>IsInRole</c>.
    /// <see cref="RaskRoles.Admin" /> by default; <see langword="null" /> turns choosing off.
    /// </summary>
    /// <remarks>
    /// Read from the principal your sign-in builds, at every choice. A token that names its administrator another way
    /// (an <c>isAdmin</c> claim) adds a role claim for this, as ASP.NET's <c>[Authorize(Roles = …)]</c> would need.
    /// </remarks>
    public string? Role { get; set; } = RaskRoles.Admin;

    /// <summary>
    /// Whether the signed-in user belongs to a tenant of their own, and so is refused whatever role they hold:
    /// somebody signed in to one customer never acts in another. Nobody does by default.
    /// </summary>
    /// <remarks>
    /// Answer from what the sign-in says about the <b>account</b>, not the tenant the user acts in now: once an
    /// administrator has chosen, the principal may carry the chosen tenant too, and they must still be able to choose
    /// again or leave.
    /// </remarks>
    public Func<ClaimsPrincipal, bool> BelongsToTenant { get; set; } = static _ => false;

    /// <summary>
    /// What names the sign-in a choice belongs to — the id of the session, of the refresh token — read from the
    /// principal; <see langword="null" /> for a principal that names none. Unset by default.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Set, a choice is remembered by it, and every open page of the same sign-in follows: at its next event it acts in
    /// the tenant chosen last, re-rendered, with <c>rask:tenant</c> (<c>Tenant.ClaimType</c>) swapped on its principal.
    /// <see cref="Cookie" /> sets it.
    /// </para>
    /// <para>
    /// Name the sign-in, not the user: the same user signed in again — on another device, after a sign-out — starts with
    /// no tenant chosen. What it returns is hashed before it is kept or written anywhere.
    /// </para>
    /// </remarks>
    public Func<ClaimsPrincipal, string?>? SignIn { get; set; }

    /// <summary>Whether Rask keeps the choice in its own <c>rask-tenant</c> cookie (<see cref="Cookie" />).</summary>
    internal bool KeepsCookie { get; private set; }

    /// <summary>
    /// Keeps the choice in Rask's own cookie, so the app writes nothing: every request of the sign-in
    /// <paramref name="signIn" /> names then carries the chosen tenant as a <c>rask:tenant</c> claim.
    /// </summary>
    /// <param name="signIn">What names the sign-in the choice belongs to (<see cref="SignIn" />).</param>
    /// <returns>These options, for further settings.</returns>
    /// <remarks>
    /// <para>
    /// The cookie, <c>rask-tenant</c>, is protected by ASP.NET Data Protection and holds the tenant and a hash of the
    /// sign-in: <c>HttpOnly</c>, <c>Secure</c>, <c>SameSite=Lax</c>, for the browser session only. A cookie of another
    /// sign-in, or one somebody altered, is ignored.
    /// </para>
    /// <para>
    /// Nothing is trusted from it alone: on every request the user must still hold <see cref="Role" />, must not
    /// <see cref="BelongsToTenant" />, and the app's <c>find</c> must still know the tenant — asked once per request,
    /// and only for a user who may choose.
    /// </para>
    /// </remarks>
    public TenantChoiceOptions Cookie(Func<ClaimsPrincipal, string?> signIn)
    {
        ArgumentNullException.ThrowIfNull(signIn);
        SignIn = signIn;
        KeepsCookie = true;
        return this;
    }
}
