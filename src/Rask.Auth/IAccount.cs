using System.ComponentModel;
using System.Security.Claims;
using Rask.Data;
using Rask.Values;

namespace Rask.Auth;

/// <summary>
/// What Rask.Auth reads and writes on the application's <c>User</c>: the members the build generates into it because it
/// says <see cref="IUser" /> — <c>public sealed partial class User : Aggregate&lt;UserId&gt;, IUser</c>.
/// </summary>
/// <remarks>
/// <para>
/// Machinery: the app never implements it by hand, never names it, and never calls <see cref="Write" /> — that takes an
/// <see cref="AccountWrite" />, which only Rask.Auth can make. The credentials therefore change only through
/// Rask.Auth's own flows (<c>User.Register</c>, <c>User.ResetPassword</c>, <c>User.ConfirmEmail</c>, <c>Accounts</c>).
/// </para>
/// <para>
/// The public members — <see cref="Email" />, <see cref="EmailConfirmedAt" />, <see cref="PasswordChangedAt" />,
/// <see cref="Roles" />, <see cref="IsEmailConfirmed" />, <see cref="IsInRole" />, <see cref="GrantRole" /> — are the
/// user's own, read on it and on its read face (<c>UserRead</c>).
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IAccount : IUser
{
    /// <summary>
    /// The address, trimmed and lower-cased. What the account signs in with, and unique — unless a property of the app's
    /// says <see cref="SignInNameAttribute">[SignInName]</see>, when it is empty: such an account has no address.
    /// </summary>
    string Email { get; }

    /// <summary>The password as it is stored: its hash, never shown (column <c>PasswordHash</c>).</summary>
    PasswordHash Password { get; }

    /// <summary>When the address was confirmed, or <see langword="null" /> while it has not been.</summary>
    Timestamp? EmailConfirmedAt { get; }

    /// <summary>When the password last changed, or <see langword="null" /> when it never has since registering.</summary>
    Timestamp? PasswordChangedAt { get; }

    /// <summary>The roles this user holds, such as <c>admin</c>. The principal carries each one.</summary>
    IReadOnlyList<string> Roles { get; }

    /// <summary>Whether the address has been confirmed.</summary>
    bool IsEmailConfirmed { get; }

    /// <summary>The <see cref="Guid" /> Rask carries this account as: its key, or the one its key holds.</summary>
    Guid AccountId { get; }

    /// <summary>
    /// The tenant the user belongs to as the <see cref="Guid" /> Rask carries it, <see cref="Guid.Empty" /> for none: the
    /// indexed copy of the app's own <c>TenantId</c> column, kept in step at every save.
    /// </summary>
    Guid TenantKey { get; }

    /// <summary>Whether this user holds <paramref name="role" />.</summary>
    /// <param name="role">The role.</param>
    /// <returns><see langword="true" /> when its name is among <see cref="Roles" />.</returns>
    bool IsInRole(Role role);

    /// <summary>Gives this user <paramref name="role" />. Holding it already changes nothing.</summary>
    /// <param name="role">The role.</param>
    void GrantRole(Role role);

    /// <summary>
    /// Claims of the user's own, carried by the principal Rask.Auth issues: what the app's <c>private IEnumerable&lt;Claim&gt;
    /// Claims()</c> returns, none when it declares none.
    /// </summary>
    /// <returns>The extra claims.</returns>
    IEnumerable<Claim> Claims();

    /// <summary>
    /// Marks the account deleted — the user's own public <c>Delete()</c>, generated as <c>public new void Delete() =&gt;
    /// base.Delete();</c> unless the app writes one — called by <c>User.Delete(id)</c> before the account, its sessions and
    /// its passkeys go, so a <c>Delete()</c> of the app's that checks or records something runs first.
    /// </summary>
    void Delete();

    /// <summary>Applies a change of the credentials Rask.Auth decided on. Called by Rask.Auth only.</summary>
    /// <param name="write">The change; only Rask.Auth makes one.</param>
    void Write(AccountWrite write);
}
