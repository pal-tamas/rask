using Rask.Core.Globalization;

namespace Rask;

public static partial class Format
{
    // "C0", "C1" and "C2": an amount to as many places as it has, of the two money is written to.
    private static readonly string[] MoneyPlaces = ["C0", "C1", "C2"];

    /// <summary>
    ///     An amount of the visitor's own currency, where and how the culture writes one, to at most two places and with
    ///     none of a column's padding zeros: <c>1 200 Ft</c> and <c>1 764,6 Ft</c> in Hungarian, <c>$1,200</c> and
    ///     <c>$1,764.6</c> in English.
    /// </summary>
    /// <remarks>
    ///     The currency is the culture's country's: a language alone (<c>"hu"</c>, <c>"en"</c>) is read as its main
    ///     country's (Hungary, the United States), as a neutral culture names no currency. A runtime with no culture data
    ///     — a browser app that ships no ICU — writes English as US English (<c>$</c>), and any other language's
    ///     currency as <c>¤</c>; write a <see cref="Values.Money" /> with <see cref="Money(Values.Money)" /> there.
    /// </remarks>
    /// <param name="amount">The amount, rounded half away from zero to two places.</param>
    /// <returns>The amount as the visitor writes one.</returns>
    public static string Money(decimal amount)
    {
        var rounded = Math.Round(amount, MoneyPlaces.Length - 1, MidpointRounding.AwayFromZero);
        return rounded.ToString(MoneyPlaces[PlacesIn(rounded)], FormattingCulture.Of(Culture).NumberFormat);
    }

    /// <summary>
    ///     <paramref name="money" /> as the visitor's language writes it, in its currency's sign and to the places CLDR
    ///     writes that currency in: <c>1 764,60 €</c> and <c>44 514 Ft</c> in Hungarian, <c>€1,764.60</c> in English —
    ///     what <c>money.ToString()</c> and <c>$"{money}"</c> write.
    /// </summary>
    /// <param name="money">The amount and its currency.</param>
    /// <returns>The amount as the visitor writes one.</returns>
    public static string Money(Values.Money money) => MoneyText.Write(money, Culture);

    // How many places a number rounded to two has: 0 for 1200.00, 1 for 1200.50, 2 for 1200.05.
    private static int PlacesIn(decimal rounded)
    {
        var places = 0;
        for (var at = rounded; places < MoneyPlaces.Length - 1 && at != decimal.Truncate(at); at *= 10)
        {
            places++;
        }

        return places;
    }
}
