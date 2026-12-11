using System.Globalization;
using Rask.Values;

namespace Rask.Core.Globalization;

/// <summary>
///     How an amount of money is written in a language: <c>1 764,60 €</c> and <c>44 514 Ft</c> in Hungarian,
///     <c>€1,764.60</c> and <c>Ft 44,514</c> in English — what <c>Intl.NumberFormat</c> writes with
///     <c>style: "currency"</c> and <c>currencyDisplay: "narrowSymbol"</c>.
/// </summary>
/// <remarks>
///     The sign is CLDR's for the language (<see cref="Currency.Symbol" />), the code where the app ships no data for
///     it; the places are the ones CLDR writes the currency in; the digits, separators and where the sign goes are the
///     culture's own. A sign that ends in a letter (<c>Ft</c>, <c>EUR</c>) is set apart from the digits by a space where
///     the culture writes its own sign against them, as CLDR's currency spacing does.
/// </remarks>
internal static class MoneyText
{
    /// <summary><paramref name="money" /> as <paramref name="culture" /> writes it.</summary>
    internal static string Write(Money money, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(money);
        var formatting = FormattingCulture.Of(culture);
        var places = money.Currency.WrittenPlaces;
        var rounded = decimal.Round(money.Amount, places, MidpointRounding.AwayFromZero);
        var format = CurrencyMarks.Signed(formatting.NumberFormat, money.Currency.Symbol(culture));
        return rounded.ToString("C" + places.ToString(CultureInfo.InvariantCulture), format);
    }
}
