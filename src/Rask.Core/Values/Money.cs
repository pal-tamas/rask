using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     An amount and its currency, together: euros are never added to dollars. It is stored as two columns and written as the reader's
///     language writes it.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Type</term><description>Holds</description></listheader>
///         <item><term><c>Money</c></term><description>an amount in a <c>Currency</c></description></item>
///         <item><term><c>VatRate</c></term><description>a percentage, 0 to 100</description></item>
///         <item><term><c>Pricing</c></term><description>gross, net, the tax and both unit prices, worked out from the one you have</description></item>
///         <item><term><c>Currency</c>, <c>Country</c></term><description>the ISO lists: <c>Currency.EUR</c>, <c>Country.Of("at")</c></description></item>
///     </list>
///     <para>
///         An amount keeps every digit until you say <c>Rounded()</c>, which rounds to the currency's own places. An app with a single
///         currency holds a <c>Number</c> with two places and writes it with <c>Format.Money</c>.
///     </para>
///     <para>
///         In <c>Configure</c>, <c>b.Money(i => i.Total, Currency.EUR)</c> keeps a sum that is always in one currency in one column.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Dividing a total and rounding each part: the parts no longer make the total. <c>Allocation.Split</c> hands the last cent to one
///         of them.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Bill : Aggregate<BillId>
/// {
///     public Pricing Price { get; private set; }
///
///     public static Task<Bill> Of(Money gross, VatRate vat) =>
///         Create<Bill>(() => new Bill { Price = Pricing.FromGross(gross, vat, quantity: 1) });
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var bill = await Bill.Of(new Money(119m, Currency.EUR), VatRate.Create(19m));
/// var text = $"{bill.Price.Net} and {bill.Price.Vat} tax";
///     ]]></code>
/// </example>
/// <page address="money" title="Money" group="Data" order="18" steps="none" members="Money" search="Money, currency and VAT as value objects in C#" />
/// <param name="Amount">The amount, exact.</param>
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
