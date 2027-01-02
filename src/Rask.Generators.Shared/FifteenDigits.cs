using System.Globalization;

namespace Rask.Generators.Shared;

/// <summary>
///     A <see cref="double" /> as the decimal a person means by it: rounded to the 15 significant digits a double is
///     good for, the way Excel and the .NET Framework's <c>(decimal)</c> conversion read one. <c>533.01</c> is
///     <c>533.01m</c>, <c>0.1 + 0.2</c> is <c>0.3m</c>, and an hour and twenty minutes is <c>1.33333333333333m</c>.
/// </summary>
/// <remarks>
///     The one rule behind <c>Rask.Decimals.ToDecimal</c> (Rask.Core), a workbook's number cell (Rask.Xlsx) and a
///     value object's stated bounds (the generators), source-linked into each so none depends on another.
///     <see langword="null" /> for what no decimal holds — NaN, an infinity, or a number beyond ±7.9e28 once
///     rounded; a value too small to show in 28 places is <c>0m</c>, and <c>-0.0</c> is plain <c>0m</c>.
/// </remarks>
internal static class FifteenDigits
{
    /// <summary>The decimal <paramref name="value" /> rounds to at 15 significant digits, or null when none holds it.</summary>
    internal static decimal? Of(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return null;
        }

#if NET
        // "-1.23456789012345E-308" is the longest G15 writes: 22 characters.
        System.Span<char> text = stackalloc char[32];
        if (!value.TryFormat(text, out var written, "G15", CultureInfo.InvariantCulture)
            || !decimal.TryParse(text[..written], NumberStyles.Float, CultureInfo.InvariantCulture, out var read))
        {
            return null;
        }
#else
        if (!decimal.TryParse(value.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var read))
        {
            return null;
        }
#endif

        // -0.0 reads back as a decimal zero with its sign set, and 1e-30 as zero to 28 places: both are plain 0.
        return read == 0m ? 0m : read;
    }
}
