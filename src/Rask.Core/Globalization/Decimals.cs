using System.Globalization;
using Rask.Generators.Shared;

namespace Rask;

/// <summary>
///     A <see cref="double" /> as the decimal a person means by it: <c>hours.ToDecimal()</c>.
/// </summary>
/// <remarks>
///     From .NET 11 the <c>(decimal)</c> conversion and <see cref="Convert.ToDecimal(double)" /> are exact, so
///     <c>(decimal)533.01</c> is <c>533.00999999999999090505298227</c>: the binary value the double stands for. <see cref="ToDecimal" /> rounds to the 15 significant digits a double is good for instead,
///     the way Excel and earlier .NET read one.
/// </remarks>
public static class Decimals
{
    extension(double value)
    {
        /// <summary>
        ///     The decimal this number rounds to at 15 significant digits: <c>533.01</c> is <c>533.01m</c>,
        ///     <c>0.1 + 0.2</c> is <c>0.3m</c>, <c>3.0</c> is <c>3m</c>, and <c>-0.0</c> and a number too small for
        ///     28 places are <c>0m</c>. Independent of the current culture; allocates nothing.
        /// </summary>
        /// <returns>The decimal.</returns>
        /// <exception cref="OverflowException">
        ///     The number is NaN, an infinity, or beyond what a decimal holds (±7.9e28) once rounded.
        /// </exception>
        public decimal ToDecimal()
        {
            if (double.IsNaN(value))
            {
                throw new OverflowException("NaN is not a number, so no decimal holds it.");
            }

            if (double.IsInfinity(value))
            {
                throw new OverflowException(value > 0 ? "+∞ is no number a decimal holds." : "-∞ is no number a decimal holds.");
            }

            return FifteenDigits.Of(value)
                ?? throw new OverflowException($"{value.ToString("G15", CultureInfo.InvariantCulture)} is beyond what a decimal holds (±7.9e28).");
        }
    }
}
