using System.Globalization;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// A numbered account — <c>User : Aggregate&lt;int&gt;</c>, <c>Aggregate&lt;long&gt;</c>, or a typed id over either — between
/// its number and the <see cref="Guid" /> Rask carries it as: the number in the last eight bytes, big-endian, the first eight
/// zero, as a numbered tenant is carried. User <c>42</c> is <c>00000000-0000-0000-0000-00000000002a</c>.
/// </summary>
internal static class AccountNumber
{
    /// <summary>Reads the number <paramref name="id" /> carries into an <see cref="int" />, when it carries one that fits.</summary>
    internal static bool TryRead(Guid id, out int number)
    {
        if (TenantNumber.TryRead(id, out var wide) && wide is >= int.MinValue and <= int.MaxValue)
        {
            number = (int)wide;
            return true;
        }

        number = 0;
        return false;
    }

    /// <summary>Reads the number <paramref name="id" /> carries, when it carries one.</summary>
    internal static bool TryRead(Guid id, out long number) => TenantNumber.TryRead(id, out number);

    /// <summary>Whether <paramref name="id" /> carries a number that fits <paramref name="number" /> — <see cref="int" /> or <see cref="long" />.</summary>
    internal static bool Fits(Guid id, Type number) =>
        number == typeof(int) ? TryRead(id, out int _) : TryRead(id, out long _);

    /// <summary>The number <paramref name="id" /> carries, as <typeparamref name="TValue" />.</summary>
    /// <typeparam name="TValue"><see cref="int" /> or <see cref="long" />.</typeparam>
    /// <exception cref="InvalidOperationException"><paramref name="id" /> carries no number that fits.</exception>
    internal static TValue Of<TValue>(Guid id)
        where TValue : struct
    {
        if (typeof(TValue) == typeof(int) && TryRead(id, out int number32))
        {
            return (TValue)(object)number32;
        }

        if (typeof(TValue) == typeof(long) && TryRead(id, out long number64))
        {
            return (TValue)(object)number64;
        }

        throw new InvalidOperationException(
            $"The account {id} is no {typeof(TValue).Name}: an account keyed by a number is carried as a Guid that holds the number.");
    }

    /// <summary>The <see cref="Guid" /> that carries <paramref name="number" />.</summary>
    internal static Guid ToGuid(long number) => TenantNumber.ToGuid(number);

    /// <summary>
    /// The account's id as a claim, a link or a token names it: the number for a numbered account, the <see cref="Guid" />
    /// otherwise.
    /// </summary>
    /// <param name="id">The account, as the <see cref="Guid" /> Rask carries it.</param>
    internal static string Text(Guid id) =>
        AuthUser.IsNumbered && TenantNumber.TryRead(id, out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : id.ToString();

    /// <summary>
    /// The account a claim, a link or a token names — <see cref="Text" /> read back — or null when it names none. A number
    /// names an account only in an app whose accounts are numbered.
    /// </summary>
    /// <param name="text">The id as written.</param>
    internal static Guid? Parse(string? text) => CurrentUser.FromClaim(text, AuthUser.IsNumbered);
}
