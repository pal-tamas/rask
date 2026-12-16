using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// The tenant an account belongs to: the app's own <c>TenantId</c> column, the one its
/// <c>public BelongsTo&lt;Tenant&gt;? Tenant { get; }</c> keeps, in its tenant's key — the tenant's typed id, its number, or a <see cref="Guid" /> — and optional, because an administrator
/// belongs to none.
/// </summary>
/// <remarks>
/// <para>
/// The column is the app's, exactly as on any table that belongs to the tenant: <c>User</c> declares
/// <c>public BelongsTo&lt;Tenant&gt;? Tenant { get; }</c>, optional, and Rask writes it. Unlike
/// such a table the accounts are not filtered on the write side — sign-in finds an account before it knows its tenant,
/// and an administrator's row has none — so Rask.Auth maps the column itself, and the <c>Tenant</c> reference on an
/// account says its type and the foreign key to the tenant. The user's read face is filtered by the tenant in flight
/// like any table of the tenant, and reads the users of no tenant inside <c>Tenant.None()</c>.
/// </para>
/// <para>
/// Beside it Rask.Auth keeps <c>TenantKey</c>, the same tenant as the <see cref="Guid" /> the framework carries with
/// <see cref="Guid.Empty" /> for none, which is what the unique index on the sign-in name is over and what the principal
/// is built from.
/// </para>
/// </remarks>
internal static class AccountTenant
{
    private const string TenantMember = "Tenant";

    /// <summary>Maps the account's <c>TenantId</c> in the type it keeps its tenant in, and the <c>TenantKey</c> beside it.</summary>
    /// <typeparam name="TUser">The account type.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="b">The account's builder.</param>
    /// <exception cref="InvalidOperationException">It declares a <c>TenantId</c> no tenant is kept in, or not its tenant's key.</exception>
    internal static void Map<TUser, TKey>(EntityTypeBuilder<TUser> b)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull
    {
        // The user's `BelongsTo<Tenant>? Tenant` keeps the column through the entity's indexer, as every reference does:
        // mapped here in that one shape, so its reference (mapped later, with the conventions) finds it, not a second owner.
        if (BelongsToKeys.Find(typeof(TUser), TenantMember) is { } tenant)
        {
            b.IndexerProperty(tenant.Key, Columns.TenantId);
        }
        else
        {
            b.Property(TenantColumn.TypeFor(b.Metadata), Columns.TenantId);
        }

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
        if (TenantInFlight.Key is not { } tenant || tenant == TenantInFlight.Nobody)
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
