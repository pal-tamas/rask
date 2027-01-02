using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Rask.Core.Globalization;

/// <summary>
///     A culture's patterns for an amount of money written in another sign than its own currency's — what
///     <see cref="MoneyText" /> writes a <see cref="Values.Money" /> with: CLDR's sign for the currency (<c>€</c>,
///     <c>Ft</c>), or its code where the app ships no CLDR data for the language.
/// </summary>
internal static class CurrencyMarks
{
    // A read-only culture's patterns with another sign in its own currency's place, made once per pair.
    private static readonly ConditionalWeakTable<NumberFormatInfo, ConcurrentDictionary<string, NumberFormatInfo>> Resigned = new();

    /// <summary>
    ///     <paramref name="format" /> writing <paramref name="sign" /> where its own currency's sign goes. A sign whose
    ///     end at the digits is a letter is set apart from them by a space where the culture writes its sign against
    ///     them, as CLDR's currency spacing does: <c>€1,200</c> and <c>CA$1,200</c>, but <c>Ft 1,200</c> and
    ///     <c>EUR 1,200</c>.
    /// </summary>
    internal static NumberFormatInfo Signed(NumberFormatInfo format, string sign)
    {
        if (string.Equals(format.CurrencySymbol, sign, StringComparison.Ordinal))
        {
            return format;
        }

        return format.IsReadOnly
            ? Resigned.GetOrCreateValue(format).GetOrAdd(sign, static (code, own) => Resign(own, code), format)
            : Resign(format, sign);
    }

    private static NumberFormatInfo Resign(NumberFormatInfo format, string sign)
    {
        // Before the digits its last letter meets them, after them its first.
        var before = sign.Length > 0 && char.IsLetter(sign[^1]);
        var after = sign.Length > 0 && char.IsLetter(sign[0]);
        var resigned = (NumberFormatInfo)format.Clone();
        resigned.CurrencySymbol = sign;
        resigned.CurrencyPositivePattern = format.CurrencyPositivePattern switch
        {
            0 when before => 2, // $n → $ n
            1 when after => 3, // n$ → n $
            _ => format.CurrencyPositivePattern,
        };
        resigned.CurrencyNegativePattern = format.CurrencyNegativePattern switch
        {
            0 when before => 14, // ($n) → ($ n)
            1 when before => 9, // -$n → -$ n
            2 when before => 12, // $-n → $ -n
            3 when before => 11, // $n- → $ n-
            4 when after => 15, // (n$) → (n $)
            5 when after => 8, // -n$ → -n $
            6 when after => 13, // n-$ → n- $
            7 when after => 10, // n$- → n $-
            _ => format.CurrencyNegativePattern,
        };
        return NumberFormatInfo.ReadOnly(resigned);
    }
}
