using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Core.Forms;

/// <summary>A day as its reader writes it: shown in their culture's short form, and read from any of the ways they type one.</summary>
/// <remarks>
///     A Hungarian reader's 5 January 2027 is <c>2027. 01. 05.</c>, <c>2027.01.05</c>, <c>2027-01-05</c>, <c>27.1.5</c>, <c>20270105</c>, <c>01.05</c> and
///     <c>0105</c> (this year's), or <c>2027. január 5.</c>; an American one's <c>1/5/2027</c>, <c>01052027</c>, <c>Jan 5</c>. Numbers go by the culture's order of
///     day, month and year, unless a year of four digits says where it stands.
/// </remarks>
internal static class DayText
{
    // What stands between the numbers of a day, in every culture's short form and in how people type them.
    private const string Marks = " .,-/\u00B7\u00A0\u202F\u200E\u200F\u2013";

    /// <summary>The day in the reader's short form.</summary>
    internal static string Show(DateOnly day, CultureInfo culture) => day.ToString("d", culture);

    /// <summary>The day <paramref name="text" /> names, or null when it names none. A day with no year is one of <paramref name="today" />'s year.</summary>
    internal static DateOnly? Read(string text, CultureInfo culture, DateOnly today)
    {
        var typed = text.Trim();
        if (DateOnly.TryParseExact(typed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso))
        {
            return iso.Year < 1000 ? null : iso;
        }

        // Another calendar's years and months, and months by name, are the culture's own to read.
        if (culture.DateTimeFormat.Calendar is not GregorianCalendar || !Numbers(typed, out var numbers))
        {
            return DateOnly.TryParse(typed, culture, DateTimeStyles.None, out var named) && named.Year >= 1000 ? named : null;
        }

        var order = Order(culture.DateTimeFormat.ShortDatePattern);
        return numbers switch
        {
            [{ Length: 4 } y, var m, var d] => Day(y, m, d),
            [var a, var b, { Length: 4 } y] => order is "ymd" ? Day(y, b, a) : InOrder(order.Replace("y", "", StringComparison.Ordinal) + "y", [a, b, y], culture),
            [_, _, _] => InOrder(order, numbers, culture),
            [{ Length: <= 2 } a, { Length: <= 2 } b] => ThisYear(order, a, b, today),
            [{ Length: 8 } run] => InOrder(order, Cut(run, order, 4), culture) ?? InOrder("ymd", Cut(run, "ymd", 4), culture),
            [{ Length: 6 } run] => InOrder(order, Cut(run, order, 2), culture),
            [{ Length: 4 } run] => ThisYear(order, run[..2], run[2..], today),
            _ => null,
        };
    }

    // Digits and the marks between them; false when anything else is there.
    private static bool Numbers(string text, out string[] numbers)
    {
        var digits = string.Concat(text.Select(static c => char.IsDigit(c) ? (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)) : c));
        numbers = digits.Split(Marks.ToCharArray(), StringSplitOptions.RemoveEmptyEntries);
        return Array.TrueForAll(numbers, static number => number.All(char.IsAsciiDigit));
    }

    // "ymd", "dmy" or "mdy": the first of each letter in the culture's pattern.
    private static string Order(string pattern) =>
        string.Concat(pattern.Where(static c => c is 'y' or 'M' or 'd').Select(char.ToLowerInvariant).Distinct());

    private static string[] Cut(string run, string order, int year)
    {
        var parts = new string[order.Length];
        var at = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            var length = order[i] is 'y' ? year : 2;
            parts[i] = run.Substring(at, length);
            at += length;
        }

        return parts;
    }

    private static DateOnly? ThisYear(string order, string a, string b, DateOnly today)
    {
        var year = today.Year.ToString("0000", CultureInfo.InvariantCulture);
        return order.IndexOf('m', StringComparison.Ordinal) < order.IndexOf('d', StringComparison.Ordinal) ? Day(year, a, b) : Day(year, b, a);
    }

    private static DateOnly? InOrder(string order, string[] parts, CultureInfo culture)
    {
        string Part(char name) => parts[order.IndexOf(name, StringComparison.Ordinal)];
        var year = Part('y');
        if (year.Length == 2)
        {
            year = culture.Calendar.ToFourDigitYear(int.Parse(year, CultureInfo.InvariantCulture)).ToString("0000", CultureInfo.InvariantCulture);
        }

        return Day(year, Part('m'), Part('d'));
    }

    // A year has four digits, and is no slip of the hand such as 0227.
    private static DateOnly? Day(string year, string month, string day) =>
        year.Length == 4 && year[0] != '0' && month.Length <= 2 && day.Length <= 2
        && DateOnly.TryParseExact($"{year}-{month.PadLeft(2, '0')}-{day.PadLeft(2, '0')}", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var read)
            ? read
            : null;
}
