using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// An account's key, and the <see cref="Guid" /> Rask carries it as: a <see cref="Guid" /> is itself, a <see cref="string" />
/// is that <see cref="Guid" /> written out as <c>Guid.ToString()</c> writes it, an <see cref="int" /> or a <see cref="long" />
/// is the number the <see cref="Guid" /> carries (<c>42</c> is <c>00000000-0000-0000-0000-00000000002a</c>, as a numbered
/// tenant is), and a typed id (<c>UserId(Guid Value)</c>, <c>UserId(int Value)</c>, <c>UserId(long Value)</c>) is what its
/// value is.
/// </summary>
/// <remarks>
/// <para>
/// Every row Rask.Auth keeps about an account — its sessions, its passkeys, the instance claim — and every claim and event
/// names it by that <see cref="Guid" />, which is also the user in flight the framework carries. So a typed, a text or a
/// numbered key is not a second kind of account, only a second spelling of the same one. The tables Rask.Auth owns keep it
/// in the key's own column type: a <see cref="Guid" /> column for a key over a <see cref="Guid" /> (a <c>UserId</c> over one
/// is stored as the column it replaces), and an <see cref="int" /> or a <see cref="long" /> column for a numbered one.
/// </para>
/// <para>
/// A typed id is crossed by the two functions the generated code hands <c>AuthUser.Use</c> (<c>value =&gt; new UserId(value)</c>,
/// <c>id =&gt; id.Value</c>), so nothing here reflects over it. A numbered account's key is the store's: a new one is left at
/// zero, and the identity column numbers it on insert.
/// </para>
/// </remarks>
/// <typeparam name="TKey">The account's key type.</typeparam>
internal static class AccountKey<TKey>
    where TKey : notnull
{
    // EF.Property names the key by its name, so one query serves either key type without a cast inside it.
    private const string KeyProperty = nameof(Entity<Guid>.Id);

    private static Func<Guid, TKey>? _wrap;
    private static Func<TKey, Guid>? _unwrap;
#pragma warning disable S2743 // one per key type is the point: the number a typed id holds is that id's own
    private static Type? _typedNumber;
#pragma warning restore S2743

    /// <summary>Whether <typeparamref name="TKey" /> is a key Rask.Auth can carry.</summary>
    internal static bool IsSupported =>
        typeof(TKey) == typeof(Guid) || typeof(TKey) == typeof(string) || NumberType is not null || IsTyped;

    /// <summary>Whether <typeparamref name="TKey" /> is a typed id the generated code named.</summary>
    internal static bool IsTyped => _wrap is not null;

    /// <summary>Whether <typeparamref name="TKey" /> is numbered by the store: an <see cref="int" />, a <see cref="long" />, or a typed id over one.</summary>
    internal static bool IsNumbered => NumberType is not null;

    /// <summary>The number the key holds — <see cref="int" /> or <see cref="long" /> — or null for a key over a <see cref="Guid" />.</summary>
    internal static Type? NumberType =>
        typeof(TKey) == typeof(int) || typeof(TKey) == typeof(long) ? typeof(TKey) : _typedNumber;

    /// <summary>Makes <typeparamref name="TKey" /> a typed id over a <see cref="Guid" />, crossed by these two functions.</summary>
    /// <param name="wrap">The id holding a value: <c>value =&gt; new UserId(value)</c>.</param>
    /// <param name="unwrap">The value an id holds: <c>id =&gt; id.Value</c>.</param>
    internal static void Typed(Func<Guid, TKey> wrap, Func<TKey, Guid> unwrap)
    {
        _wrap = wrap;
        _unwrap = unwrap;
        _typedNumber = null;
    }

    /// <summary>Makes <typeparamref name="TKey" /> a typed id over a number, crossed by these two functions.</summary>
    /// <typeparam name="TValue">The number it holds: <see cref="int" /> or <see cref="long" />.</typeparam>
    /// <param name="wrap">The id holding a value: <c>value =&gt; new UserId(value)</c>.</param>
    /// <param name="unwrap">The value an id holds: <c>id =&gt; id.Value</c>.</param>
    internal static void Numbered<TValue>(Func<TValue, TKey> wrap, Func<TKey, TValue> unwrap)
        where TValue : struct
    {
        _wrap = id => wrap(AccountNumber.Of<TValue>(id));
        _unwrap = key => CurrentKey.ToGuid(unwrap(key));
        _typedNumber = typeof(TValue);
    }

    /// <summary>Refuses a key Rask.Auth cannot carry, naming the ones it can.</summary>
    /// <param name="user">The account type, for the message.</param>
    /// <exception cref="NotSupportedException"><typeparamref name="TKey" /> is none of them.</exception>
    internal static void Require(Type user)
    {
        if (!IsSupported)
        {
            throw new NotSupportedException(
                $"{user.Name} is keyed by a {typeof(TKey).Name}. An account is keyed by a typed id — "
                + "Aggregate<UserId> with `public readonly partial record struct UserId(Guid Value);`, or over an int or a long — "
                + "by a Guid, an int or a long, or by a string holding a Guid, because Rask carries the signed-in user as a Guid "
                + "(a number inside one, as a numbered tenant is): the user in flight, a session's UserId, the events. A typed id "
                + "is named to Rask.Auth by the generated code of the project that declares the user.");
        }
    }

    /// <summary>
    /// A new account's key: a new version-7 <see cref="Guid" /> for a key over one, and zero for a numbered key, which the
    /// identity column numbers on insert.
    /// </summary>
    internal static TKey New() => IsNumbered ? default! : From(Uuid.Create());

    /// <summary>The <see cref="Guid" /> <paramref name="key" /> carries.</summary>
    /// <exception cref="InvalidOperationException">A text key that holds no <see cref="Guid" />.</exception>
    internal static Guid Of(TKey key) => key switch
    {
        Guid id => id,
        string text when Guid.TryParse(text, out var id) => id,
        int number => CurrentKey.ToGuid(number),
        long number => CurrentKey.ToGuid(number),
        _ when _unwrap is { } unwrap => unwrap(key),
        _ => throw new InvalidOperationException(
            $"An account's key '{key}' holds no Guid. A users table keyed by text keeps a Guid in it, as Guid.ToString() "
            + "writes one, because Rask carries the signed-in user as that Guid."),
    };

    /// <summary>The key that carries <paramref name="id" />.</summary>
    /// <exception cref="InvalidOperationException">The key is numbered, and <paramref name="id" /> carries no number that fits it.</exception>
    internal static TKey From(Guid id) =>
        TryFrom(id, out var key)
            ? key
            : throw new InvalidOperationException(
                $"The account {id} is no {NumberType?.Name}: an account keyed by a number is carried as a Guid that holds the number.");

    /// <summary>The key that carries <paramref name="id" />, unless the key is numbered and <paramref name="id" /> holds no number that fits it.</summary>
    internal static bool TryFrom(Guid id, out TKey key)
    {
        if (typeof(TKey) == typeof(Guid))
        {
            key = (TKey)(object)id;
            return true;
        }

        if (typeof(TKey) == typeof(int))
        {
            var fits = AccountNumber.TryRead(id, out int number);
            key = (TKey)(object)number;
            return fits;
        }

        if (typeof(TKey) == typeof(long))
        {
            var fits = AccountNumber.TryRead(id, out long number);
            key = (TKey)(object)number;
            return fits;
        }

        if (_typedNumber is { } typed && !AccountNumber.Fits(id, typed))
        {
            key = default!;
            return false;
        }

        key = _wrap is { } wrap ? wrap(id) : (TKey)(object)id.ToString();
        return true;
    }

    /// <summary>The keys among <paramref name="ids" /> that carry an account of this key type.</summary>
    internal static List<TKey> KeysOf(IEnumerable<Guid> ids)
    {
        var keys = new List<TKey>();
        foreach (var id in ids)
        {
            if (TryFrom(id, out var key))
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>The account carrying <paramref name="id" />, as a query predicate.</summary>
    /// <typeparam name="TUser">The account type.</typeparam>
    internal static Expression<Func<TUser, bool>> Is<TUser>(Guid id)
        where TUser : Aggregate<TKey>, IAccount
    {
        if (typeof(TKey) == typeof(Guid))
        {
            return u => EF.Property<Guid>(u, KeyProperty) == id;
        }

        // A Guid that holds no number is no numbered account's: asked, it finds none.
        if (!TryFrom(id, out var key))
        {
            return u => false;
        }

        if (key is int number32)
        {
            return u => EF.Property<int>(u, KeyProperty) == number32;
        }

        if (key is long number64)
        {
            return u => EF.Property<long>(u, KeyProperty) == number64;
        }

        if (IsTyped)
        {
            // The id's own Equals, which EF Core translates to the column's = through the id's converter.
            return u => EF.Property<TKey>(u, KeyProperty).Equals(key);
        }

        var text = id.ToString();
        return u => EF.Property<string>(u, KeyProperty) == text;
    }
}
