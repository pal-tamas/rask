using System.Security.Claims;
using Rask.Core.Authentication;
using Rask.Data;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>
///     The app's user, the account Rask.Auth signs in: <c>public sealed class User : UserAggregate&lt;UserId&gt;</c>. It
///     carries what signing in needs — the address, the password's hash, its confirmation, the roles — and the calls an
///     account makes (<c>User.Register</c>, <c>User.SignIn</c>, <c>User.ResetPassword</c>, …); the app adds its own
///     columns beside them.
/// </summary>
/// <remarks>
///     <para>
///         One aggregate per app derives from it, keyed by a <see cref="Guid" />, an <see cref="int" />, a <see cref="long" />,
///         a <see cref="string" /> holding a <see cref="Guid" />, or a typed id over one of the first three — the key
///         <c>User.Current?.Id</c> returns. In an app with tenants it declares <c>public BelongsTo&lt;Tenant&gt;? Tenant { get; }</c>:
///         optional, as an administrator belongs to none. Rask.Auth puts a new account in the tenant the work is in.
///     </para>
///     <para>
///         The columns are those the generated account had — <c>Email</c>, <c>PasswordHash</c>, <c>EmailConfirmedAt</c>,
///         <c>PasswordChangedAt</c>, <c>Roles</c>, <c>TenantKey</c>, <c>CreatedAt</c>, <c>UpdatedAt</c> — so a users table
///         made under it needs no migration. The credentials have private setters and change only through Rask.Auth's own
///         flows. <see cref="Roles" /> is the app's to change, through <see cref="GrantRole" /> and <see cref="RevokeRole" />.
///     </para>
///     <para>
///         The user may be deleted (<c>User.Delete(id)</c>, which takes its sessions and passkeys with it). A user that checks
///         or records something first overrides <see cref="Delete" /> and calls <c>base.Delete()</c>; one that puts claims of
///         its own on the principal overrides <see cref="Claims" />. It replaces the retired <c>IUser</c> marker (RASK351
///         moves a class onto it).
///     </para>
/// </remarks>
/// <typeparam name="TKey">The user's key.</typeparam>
public abstract class UserAggregate<TKey> : Aggregate<TKey>, IAccount
    where TKey : notnull
{
    /// <summary>When the account was registered. Rask stamps it.</summary>
    public Moment CreatedAt { get; } = StampColumn.Unset;

    /// <summary>When the account last changed. Rask stamps it.</summary>
    public Moment UpdatedAt { get; } = StampColumn.Unset;

    /// <summary>
    ///     The address, trimmed and lower-cased. What the account signs in with, and unique — unless a property says
    ///     <see cref="SignInNameAttribute">[SignInName]</see>, when it is empty: such an account has no address.
    /// </summary>
    public string Email { get; private set; } = "";

    /// <summary>The password as it is stored: its hash, never shown (column <c>PasswordHash</c>). Only Rask.Auth sets or checks it.</summary>
    public PasswordHash Password { get; private set; } = PasswordHash.None;

    /// <summary>When the address was confirmed, or <see langword="null" /> while it has not been.</summary>
    public Moment? EmailConfirmedAt { get; private set; }

    /// <summary>When the password last changed, or <see langword="null" /> when it never has since registering.</summary>
    public Moment? PasswordChangedAt { get; private set; }

    /// <summary>
    ///     The roles this user holds, such as <c>admin</c>, stored as one column (<c>Roles</c>, a JSON array of their names).
    ///     The principal carries each one.
    /// </summary>
    public IReadOnlyList<string> Roles { get; private set; } = [];

    /// <summary>Whether the address has been confirmed.</summary>
    public bool IsEmailConfirmed => EmailConfirmedAt is not null;

    // The tenant as the Guid Rask carries it, Guid.Empty for none: the indexed copy of TenantId, kept in step at every save
    // and read by Rask.Auth alone. EF maps it by name (AccountTenant.Map); it finds a private member of a base class.
#pragma warning disable S1144 // EF writes it by name, and Rask.Data's auditing interceptor keeps it in step
    private Guid TenantKey { get; set; }
#pragma warning restore S1144

    /// <inheritdoc />
    Guid IAccount.TenantKey => TenantKey;

    /// <inheritdoc />
    Guid IAccount.AccountId => AccountKeys.Of(Id);

    /// <summary>
    ///     Marks the account deleted: its next <c>Save()</c> deletes it, and <c>User.Delete(id)</c> takes its sessions and
    ///     passkeys with it.
    /// </summary>
    /// <remarks>
    ///     A user that checks or records something first overrides it — <c>public override void Delete() { …; base.Delete(); }</c>
    ///     — and Rask.Auth calls that override. A <c>new</c> one hides it from Rask.Auth: override it instead.
    /// </remarks>
    public new virtual void Delete() => base.Delete();

    /// <summary>Whether this user holds <paramref name="role" />.</summary>
    /// <param name="role">The role.</param>
    /// <returns><see langword="true" /> when its name is among <see cref="Roles" />.</returns>
    public bool IsInRole(Role role) => Roles.Contains(role.Name, StringComparer.Ordinal);

    /// <summary>Gives this user <paramref name="role" />. Holding it already changes nothing.</summary>
    /// <param name="role">The role.</param>
    /// <exception cref="ArgumentException">The role has no name.</exception>
    public void GrantRole(Role role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role.Name, nameof(role));
        if (!IsInRole(role))
        {
            Roles = [.. Roles, role.Name];
        }
    }

    /// <summary>Takes <paramref name="role" /> away. Not holding it changes nothing.</summary>
    /// <param name="role">The role.</param>
    /// <exception cref="ArgumentException">The role has no name.</exception>
    public void RevokeRole(Role role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role.Name, nameof(role));
        if (IsInRole(role))
        {
            Roles = [.. Roles.Where(r => !string.Equals(r, role.Name, StringComparison.Ordinal))];
        }
    }

    /// <summary>
    ///     Claims of the user's own, carried by the principal Rask.Auth issues — none unless the user overrides it:
    ///     <c>protected override IEnumerable&lt;Claim&gt; Claims() =&gt; [new("plan", Plan)];</c>
    /// </summary>
    /// <returns>The extra claims.</returns>
    protected virtual IEnumerable<Claim> Claims() => [];

    /// <inheritdoc />
    IEnumerable<Claim> IAccount.Claims() => Claims();

    /// <inheritdoc />
    void IAccount.Write(AccountWrite write)
    {
        ArgumentNullException.ThrowIfNull(write);
        if (write.NewKey)
        {
            Id = AccountKeys.New<TKey>();
        }

        if (write.Email is { } email)
        {
            Email = email;
        }

        if (write.Password is { } password)
        {
            Password = password;
        }

        if (write.Unconfirms)
        {
            EmailConfirmedAt = null;
        }

        if (write.EmailConfirmedAt is { } confirmed)
        {
            EmailConfirmedAt = confirmed;
        }

        if (write.PasswordChangedAt is { } changed)
        {
            PasswordChangedAt = changed;
        }

        if (write.Event is { } raised)
        {
            Raise(raised);
        }
    }

#pragma warning disable CA1000 // the user's own static is the DX: User.SignIn(email, password), through the app's non-generic User
    /// <inheritdoc cref="IAuth.Register(string, string, string, string)" />
    public static Task<AuthResult> Register(string email, string password, string? returnUrl = null, string? firstRunToken = null) =>
        AccountsInFlight.Auth.Register(email, password, returnUrl, firstRunToken);

    /// <inheritdoc cref="IAuth.SignIn(string, string, bool, string)" />
    public static Task<AuthResult> SignIn(string email, string password, bool remember = false, string? returnUrl = null) =>
        AccountsInFlight.Auth.SignIn(email, password, remember, returnUrl);

    /// <inheritdoc cref="IAuth.SignInWithPasskey(bool, string)" />
    public static Task<AuthResult> SignInWithPasskey(bool remember = false, string? returnUrl = null) =>
        AccountsInFlight.Auth.SignInWithPasskey(remember, returnUrl);

    /// <inheritdoc cref="IAuth.SignOut(string)" />
    public static Task SignOut(string? returnUrl = null) => AccountsInFlight.Auth.SignOut(returnUrl);

    /// <inheritdoc cref="IAuth.SignOutOtherDevices" />
    public static Task SignOutOtherDevices() => AccountsInFlight.Auth.SignOutOtherDevices();

    /// <inheritdoc cref="IAuth.SignOutEverywhere(string)" />
    public static Task SignOutEverywhere(string? returnUrl = null) => AccountsInFlight.Auth.SignOutEverywhere(returnUrl);

    /// <inheritdoc cref="IAuth.SendPasswordReset(string)" />
    public static Task<AuthResult> SendPasswordReset(string email) => AccountsInFlight.Auth.SendPasswordReset(email);

    /// <inheritdoc cref="IAuth.ResetPassword(string, string, string)" />
    public static Task<AuthResult> ResetPassword(string userId, string token, string password) =>
        AccountsInFlight.Auth.ResetPassword(userId, token, password);

    /// <inheritdoc cref="IAuth.ConfirmEmail(string, string)" />
    public static Task<AuthResult> ConfirmEmail(string userId, string token) => AccountsInFlight.Auth.ConfirmEmail(userId, token);

    /// <inheritdoc cref="IAuth.AddPasskey(string)" />
    public static Task<AuthResult> AddPasskey(string? name = null) => AccountsInFlight.Auth.AddPasskey(name);

    /// <inheritdoc cref="IAuth.RemovePasskey(Guid)" />
    public static Task<AuthResult> RemovePasskey(Guid id) => AccountsInFlight.Auth.RemovePasskey(id);

    /// <inheritdoc cref="IAuth.ActInTenant(Guid, string)" />
    public static Task<AuthResult> ActInTenant(Guid tenant, string? returnUrl = null) => AccountsInFlight.Auth.ActInTenant(tenant, returnUrl);

    /// <inheritdoc cref="IAuth.ActInTenant(long, string)" />
    public static Task<AuthResult> ActInTenant(long tenant, string? returnUrl = null) => AccountsInFlight.Auth.ActInTenant(tenant, returnUrl);

    /// <inheritdoc cref="IAuth.LeaveTenant(string)" />
    public static Task<AuthResult> LeaveTenant(string? returnUrl = null) => AccountsInFlight.Auth.LeaveTenant(returnUrl);
#pragma warning restore CA1000
}
