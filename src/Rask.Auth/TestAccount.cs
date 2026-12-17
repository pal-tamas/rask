using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
///     A test's account, as <c>User.SignIn(name, roles)</c> in Rask.Testing.Data asks for it: the row the name signs in
///     with, written when it is missing — no password, so no sign-in form ever opens it — and the principal Rask.Auth's
///     own sign-in would issue for it.
/// </summary>
/// <typeparam name="TUser">The app's user.</typeparam>
/// <typeparam name="TKey">Its key.</typeparam>
internal static class TestAccount<TUser, TKey>
    where TUser : Aggregate<TKey>, IAccount, new()
    where TKey : notnull
{
    // Synchronous on purpose: the caller signs the principal in for the test's own flow, which an awaited call would
    // leave behind when it returned.
    internal static (object User, ClaimsPrincipal Principal) SignIn(string name, Role[] roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(roles);
        AccountName<TUser, TKey>.Require();

        using var db = Db.CreateContext();
        var normalized = AccountName<TUser, TKey>.Normalize(name);
        // Read past the tenant filter, as a test seeds: a name is unique only within a tenant, and the row is the tenant in
        // flight's — or, inside Tenant.None(), the one of no tenant.
        // An app with no tenant keeps no TenantKey, and every account is the one of its name.
        // An account type of no tenant joins none (AccountTenant.JoinInFlight), so its users are found by name alone.
        var tenantKey = TenantInFlight.Key is { } tenant && tenant != TenantInFlight.Nobody && AccountTenancy.Declares(typeof(TUser))
            ? tenant
            : Guid.Empty;
        var keyed = db.Model.FindEntityType(typeof(TUser))?.FindProperty(Columns.TenantKey) is not null;
        var user = db.Set<TUser>()
            .IgnoreQueryFilters()
            .Where(AccountName<TUser, TKey>.Is(db, normalized))
            .AsEnumerable()
            .FirstOrDefault(u => !keyed || u.TenantKey == tenantKey);
        if (user is null)
        {
            user = new TUser();
            user.Write(AccountWrite.Registering(AccountName<TUser, TKey>.IsEmail ? normalized : "", PasswordHash.None));
            db.Add(user);
            AccountTenant.JoinInFlight(db, user);
            AccountName<TUser, TKey>.Write(db, user, normalized);
        }

        foreach (var role in roles)
        {
            user.GrantRole(role);
        }

        db.SaveChanges();
        return (user, AuthPrincipal.For(user, AccountName<TUser, TKey>.Of(db.Model, user)));
    }
}
