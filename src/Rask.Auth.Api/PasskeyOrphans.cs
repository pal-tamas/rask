using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Auth;

/// <summary>
///     The passkeys whose account is gone, as <c>Prune:Passkey</c> asks before each batch: which accounts the passkeys
///     name, which of those still exist, and the passkeys of the rest.
/// </summary>
/// <remarks>
///     <para>
///         Every comparison is a column against values of its own type, sent through that column's own converter — the
///         accounts asked for by <typeparamref name="TKey" />, the passkeys by <see cref="Guid" />. One
///         <c>NOT EXISTS</c> would compare the passkey's <c>user_id</c> with the account's key column, and those are stored
///         differently: on SQLite a <see cref="Guid" /> is upper-case text and a typed id lower-case text (so every
///         passkey of a typed account looked orphaned), and a text key against a PostgreSQL <c>uuid</c> does not compare
///         at all. Asked this way, a passkey whose account exists is never matched, on any provider, whatever the key.
///     </para>
///     <para>
///         The accounts are asked for only by the keys the passkeys name, so the query is as small as the passkey table,
///         and through the account type's query filters: an account an app's own soft delete hides counts as gone.
///     </para>
/// </remarks>
/// <typeparam name="TUser">The application's user aggregate.</typeparam>
/// <typeparam name="TKey">Its key: a <see cref="Guid" />, a typed id over one, or a <see cref="string" /> holding one.</typeparam>
internal static class PasskeyOrphans<TUser, TKey>
    where TUser : Authenticatable<TKey>
    where TKey : notnull
{
    private const string KeyProperty = nameof(Authenticatable.Id);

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
        var keys = named.Select(AccountKey<TKey>.From).ToList();
        return db.Set<TUser>()
            .Where(u => keys.Contains(EF.Property<TKey>(u, KeyProperty)))
            .Select(u => EF.Property<TKey>(u, KeyProperty));
    }
}
