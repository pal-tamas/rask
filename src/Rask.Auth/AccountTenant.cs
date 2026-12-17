using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// The tenant an account belongs to: the app's own <c>TenantId</c> column, in the type <c>IBelongsTo&lt;Tenant&gt;</c>
/// gives it — the tenant's typed id, its number, or a <see cref="Guid" /> — and optional, because an administrator
/// belongs to none.
/// </summary>
/// <remarks>
/// <para>
/// The column is the app's, exactly as on any table that belongs to the tenant: <c>User</c> declares
/// <c>public TenantId? TenantId { get; private set; }</c> to read and set it, or leaves it to a shadow column. Unlike
/// such a table the accounts are never stamped from the tenant in flight — an administrator's row has none — so
/// Rask.Auth maps the column itself, and <c>IBelongsTo&lt;Tenant&gt;</c> on an account says its type and the foreign key
/// to the tenant. They are FILTERED by it like any table of the tenant, on the write side and the read face alike:
/// another tenant's account is not found by its id, and inside <c>Tenant.None()</c> the users of no tenant are read.
/// Sign-in, which finds an account before it knows its tenant, and the few reads like it cross tenants through an
/// explicit <c>Tenant.Across()</c> named by its <see cref="AccountReach" /> (<see cref="AccountsAcross" />).
/// </para>
/// <para>
/// Beside it Rask.Auth keeps <c>TenantKey</c>, the same tenant as the <see cref="Guid" /> the framework carries with
/// <see cref="Guid.Empty" /> for none, which is what the unique index on the sign-in name is over and what the principal
/// is built from.
/// </para>
/// </remarks>
internal static class AccountTenant
{
    /// <summary>Maps the account's <c>TenantId</c> in the type it keeps its tenant in, and the <c>TenantKey</c> beside it.</summary>
    /// <typeparam name="TUser">The account type.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="b">The account's builder.</param>
    /// <exception cref="InvalidOperationException">
    ///     It declares a <c>TenantId</c> but no <c>IBelongsTo&lt;Tenant&gt;</c>, one no tenant is kept in, or not its tenant's key.
    /// </exception>
    internal static void Map<TUser, TKey>(EntityTypeBuilder<TUser> b)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull
    {
        // A TenantId the account declares without saying whose it is would put its users in tenants while nothing keeps
        // the accounts apart: every tenant's users read and written by every other. Refused, as the build refuses it.
        if (!AccountTenancy.Declares(typeof(TUser)) && b.Metadata.FindProperty(Columns.TenantId) is { PropertyInfo: not null })
        {
            throw new InvalidOperationException(
                $"'{typeof(TUser).Name}' declares a TenantId but says no IBelongsTo<Tenant>, so nothing keeps its users apart: " +
                $"every tenant would read and write every other tenant's accounts. Say IBelongsTo<Tenant> on '{typeof(TUser).Name}' " +
                "(the tenant aggregate its TenantId names), or drop the property for an app whose users belong to no tenant (RASK375).");
        }

        b.Property(TenantColumn.TypeFor(b.Metadata), Columns.TenantId);
        b.Property<Guid>(Columns.TenantKey).HasColumnName(Columns.TenantKey);
    }

    /// <summary>
    /// Puts a new account in the tenant the work is in — an administrator inviting someone into the tenant they act
    /// in — unless the app already gave it one.
    /// </summary>
    /// <param name="db">The context <paramref name="user" /> was added to.</param>
    /// <param name="user">The new account.</param>
    internal static void JoinInFlight(DbContext db, object user)
    {
        // An account type of no tenant joins none: nothing would keep it apart from the other tenants' accounts (RASK375).
        if (TenantInFlight.Key is not { } tenant || tenant == TenantInFlight.Nobody || !AccountTenancy.Declares(user.GetType()))
        {
            return;
        }

        var entry = db.Entry(user);
        var column = entry.Property(Columns.TenantId);
        if (column.CurrentValue is null)
        {
            column.CurrentValue = TenantColumn.ValueFor(tenant, column.Metadata.ClrType, TableOf(entry.Metadata));
        }
    }

    private static string TableOf(IReadOnlyEntityType entityType) => entityType.GetTableName() ?? entityType.ClrType.Name;
}
