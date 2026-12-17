using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
///     The passkeys whose account is gone, as <c>Prune:Passkey</c> asks before each batch: which accounts the passkeys
///     name, which of those still exist, and the passkeys of the rest.
/// </summary>
/// <remarks>
///     <para>
///         Every comparison is a column against values of its own type, sent through that column's own converter — the
///         accounts asked for by <typeparamref name="TKey" />, the passkeys by <see cref="Guid" />. One
///         <c>NOT EXISTS</c> would compare the passkey's <c>user_id</c> with the account's key column, and those may be
///         stored differently: a text key against a PostgreSQL <c>uuid</c> does not compare at all (on SQLite a
///         <see cref="Guid" /> and a typed id are one lower-case text now, where they once differed in case). Asked this way, a passkey whose account exists is never matched, on any provider, whatever the key.
///     </para>
///     <para>
///         The accounts are asked for only by the keys the passkeys name, so the query is as small as the passkey table,
///         and through the account type's query filters: an account an app's own soft delete hides counts as gone.
///     </para>
/// </remarks>
/// <typeparam name="TUser">The application's user aggregate.</typeparam>
/// <typeparam name="TKey">Its key: a <see cref="Guid" />, an <see cref="int" />, a <see cref="long" />, a typed id over one of them, or a <see cref="string" /> holding a <see cref="Guid" />.</typeparam>
internal static class PasskeyOrphans<TUser, TKey>
    where TUser : Aggregate<TKey>, IAccount
    where TKey : notnull
{
    private const string KeyProperty = nameof(Entity<Guid>.Id);

    /// <summary>The predicate one batch deletes by: the passkeys of accounts that are not there.</summary>
    internal static async Task<Expression<Func<Passkey, bool>>> Which(DbContext db, CancellationToken cancellationToken)
    {
        var named = await db.Set<Passkey>()
            .IgnoreQueryFilters()
            .Select(p => p.UserId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var gone = named.Except(await Existing(db, named, cancellationToken).ConfigureAwait(false)).ToList();
        return p => gone.Contains(p.UserId);
    }

    // The accounts among those the passkeys name that are still there, as the Guid a passkey keeps.
    private static async Task<HashSet<Guid>> Existing(DbContext db, List<Guid> named, CancellationToken cancellationToken)
    {
        if (named.Count == 0)
        {
            return [];
        }

        var found = await Accounts(db, named).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. found.Select(AccountKey<TKey>.Of)];
    }

    /// <summary>
    ///     The keys of the accounts among <paramref name="named" /> that exist: the key column against keys of its own type,
    ///     each sent through the column's own converter.
    /// </summary>
    internal static IQueryable<TKey> Accounts(DbContext db, IEnumerable<Guid> named)
    {
        var keys = AccountKey<TKey>.KeysOf(named);

        // Every tenant's accounts: the prune runs for no tenant, and an account it did not see would have its passkeys
        // taken for orphans. The soft delete's filter stays, so a deleted account's passkeys still go.
        return db.Set<TUser>()
            .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter])
            .Where(u => keys.Contains(EF.Property<TKey>(u, KeyProperty)))
            .Select(u => EF.Property<TKey>(u, KeyProperty));
    }
}
