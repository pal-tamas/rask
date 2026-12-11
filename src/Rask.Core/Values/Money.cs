using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     An amount of a currency: <c>new Money(121.45m, Currency.EUR)</c>. Written as the visitor's language writes it —
///     <c>121,45 €</c>, <c>44 514 Ft</c> in Hungarian — by <see cref="ToString()" /> and in an interpolated string.
/// </summary>
/// <remarks>
///     <para>
///         The amount is kept exactly as given: money never rounds by itself (a unit price keeps its digits).
///         <see cref="Rounded" /> rounds it to the currency's ISO 4217 minor unit, half away from zero; what is WRITTEN is
///         rounded to the places CLDR writes the currency in (HUF 0, EUR 2).
///     </para>
///     <para>
///         Arithmetic and comparison take one currency: adding euros to forints throws <see cref="CurrencyMismatch" />
///         (a <see cref="Conflict" />). Stored as two columns, <c>Price_Amount</c> and <c>Price_Currency</c>; one that
///         is always one currency is stored in one column with
///         <c>builder.Money(s =&gt; s.TotalSumEur, Currency.EUR)</c>.
///     </para>
/// </remarks>
/// <param name="Amount">The amount, exactly as given.</param>
/// <param name="Currency">Its currency.</param>
public sealed record Money(decimal Amount, Currency Currency) : IComparable<Money>, IFormattable
{
    /// <summary>The amount, exactly as given.</summary>
    public decimal Amount { get; } = Amount;

    /// <summary>Its currency.</summary>
    public Currency Currency { get; } = Currency ?? throw new ArgumentNullException(nameof(Currency));

    /// <summary>Nothing of <paramref name="currency" />: <c>0 Ft</c>.</summary>
    /// <param name="currency">The currency.</param>
    /// <returns>Zero of it.</returns>
    public static Money Zero(Currency currency) => new(0m, currency);

    /// <summary>The amount rounded to the currency's ISO 4217 minor unit, half away from zero: <c>121.455 EUR</c> → <c>121.46 EUR</c>.</summary>
    /// <returns>The rounded money.</returns>
    public Money Rounded() => new(decimal.Round(Amount, Currency.MinorUnit, MidpointRounding.AwayFromZero), Currency);

    /// <summary>The sum of two amounts of one currency.</summary>
    /// <exception cref="CurrencyMismatch">They are of two currencies.</exception>
    public static Money operator +(Money left, Money right) => new(left.Amount + Same(left, right).Amount, left.Currency);

    /// <summary>The difference of two amounts of one currency.</summary>
    /// <exception cref="CurrencyMismatch">They are of two currencies.</exception>
    public static Money operator -(Money left, Money right) => new(left.Amount - Same(left, right).Amount, left.Currency);

    /// <summary>The amount with its sign turned.</summary>
    public static Money operator -(Money money) => new(-Held(money).Amount, money.Currency);

    /// <summary>The amount times <paramref name="factor" />: a unit price times the litres.</summary>
    public static Money operator *(Money money, decimal factor) => new(Held(money).Amount * factor, money.Currency);

    /// <summary>The amount times <paramref name="factor" />.</summary>
    public static Money operator *(decimal factor, Money money) => money * factor;

    /// <summary>The amount divided by <paramref name="divisor" />: a total over the litres is the price of one.</summary>
    /// <exception cref="DivideByZeroException"><paramref name="divisor" /> is zero.</exception>
    public static Money operator /(Money money, decimal divisor) => new(Held(money).Amount / divisor, money.Currency);

    /// <summary>Whether <paramref name="left" /> is less than <paramref name="right" />, of one currency.</summary>
    /// <exception cref="CurrencyMismatch">They are of two currencies.</exception>
    public static bool operator <(Money left, Money right) => Compare(left, right) < 0;

    /// <summary>Whether <paramref name="left" /> is more than <paramref name="right" />, of one currency.</summary>
    /// <exception cref="CurrencyMismatch">They are of two currencies.</exception>
    public static bool operator >(Money left, Money right) => Compare(left, right) > 0;

    /// <summary>Whether <paramref name="left" /> is at most <paramref name="right" />, of one currency.</summary>
    /// <exception cref="CurrencyMismatch">They are of two currencies.</exception>
    public static bool operator <=(Money left, Money right) => Compare(left, right) <= 0;

    /// <summary>Whether <paramref name="left" /> is at least <paramref name="right" />, of one currency.</summary>
    /// <exception cref="CurrencyMismatch">They are of two currencies.</exception>
    public static bool operator >=(Money left, Money right) => Compare(left, right) >= 0;

    /// <inheritdoc />
    /// <exception cref="CurrencyMismatch"><paramref name="other" /> is of another currency.</exception>
    public int CompareTo(Money? other) => other is null ? 1 : Amount.CompareTo(Same(this, other).Amount);

    /// <summary>The amount as the visitor's language writes it, in its currency's sign: <c>1 764,60 €</c>, <c>44 514 Ft</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => MoneyText.Write(this, RaskCulture.Current);

    /// <summary>The amount as <paramref name="formatProvider" />'s language writes it; the visitor's when it names none.</summary>
    /// <param name="format">Unused: money is written one way.</param>
    /// <param name="formatProvider">The culture.</param>
    /// <returns>The text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) =>
        MoneyText.Write(this, formatProvider as CultureInfo ?? RaskCulture.Current);

    private static int Compare(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        return left.CompareTo(right);
    }

    private static Money Held(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return money;
    }

    // The other amount, once it is of the first one's currency.
    private static Money Same(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left.Currency.Equals(right.Currency) ? right : throw new CurrencyMismatch(left.Currency, right.Currency);
    }
}
