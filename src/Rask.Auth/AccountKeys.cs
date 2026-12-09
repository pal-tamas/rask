using System.ComponentModel;

namespace Rask.Auth;

/// <summary>
/// The <see cref="Guid" /> an account's key carries, and a new account's key: what the members the build generates into
/// the app's <c>User</c> read. Machinery; the app never calls it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class AccountKeys
{
    /// <summary>The <see cref="Guid" /> <paramref name="key" /> carries.</summary>
    /// <typeparam name="TKey">The account's key type.</typeparam>
    /// <param name="key">The key.</param>
    /// <returns>The <see cref="Guid" /> Rask carries the account as.</returns>
    public static Guid Of<TKey>(TKey key)
        where TKey : notnull => AccountKey<TKey>.Of(key);

    /// <summary>A new account's key.</summary>
    /// <typeparam name="TKey">The account's key type.</typeparam>
    /// <returns>A key over a new version-7 <see cref="Guid" />, or zero for a numbered key, which the identity column numbers on insert.</returns>
    public static TKey New<TKey>()
        where TKey : notnull => AccountKey<TKey>.New();
}
