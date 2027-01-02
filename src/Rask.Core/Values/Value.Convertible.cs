namespace Rask.Values;

// A value object of one value converts as the value it holds — .NET's own IConvertible, which code that knows nothing
// of Rask already asks: Convert.ToDecimal(litres), a workbook cell (Rask.Xlsx writes a Number as a number, a Moment as
// its UTC instant, which it writes on the wall clock of Clock.Zone, a Day as a date), a chart's axis. One of several values holds no one
// value: it says TypeCode.Object and refuses every conversion but to its own type and to its text.
public abstract partial record Value : IConvertible
{
    /// <summary>
    ///     The one value a base of one value holds, as .NET converts it — a text's string, a number's decimal, a whole
    ///     number's long, a day at midnight, a moment's UTC instant — or null for one of several values.
    /// </summary>
    private protected virtual IConvertible? Held => null;

    private IConvertible Convertible =>
        Held ?? throw new InvalidCastException($"A {GetType().Name} holds several values, not one to convert.");

    TypeCode IConvertible.GetTypeCode() => Held?.GetTypeCode() ?? TypeCode.Object;

    bool IConvertible.ToBoolean(IFormatProvider? provider) => Convertible.ToBoolean(provider);

    byte IConvertible.ToByte(IFormatProvider? provider) => Convertible.ToByte(provider);

    char IConvertible.ToChar(IFormatProvider? provider) => Convertible.ToChar(provider);

    DateTime IConvertible.ToDateTime(IFormatProvider? provider) => Convertible.ToDateTime(provider);

    decimal IConvertible.ToDecimal(IFormatProvider? provider) => Convertible.ToDecimal(provider);

    double IConvertible.ToDouble(IFormatProvider? provider) => Convertible.ToDouble(provider);

    short IConvertible.ToInt16(IFormatProvider? provider) => Convertible.ToInt16(provider);

    int IConvertible.ToInt32(IFormatProvider? provider) => Convertible.ToInt32(provider);

    long IConvertible.ToInt64(IFormatProvider? provider) => Convertible.ToInt64(provider);

    sbyte IConvertible.ToSByte(IFormatProvider? provider) => Convertible.ToSByte(provider);

    float IConvertible.ToSingle(IFormatProvider? provider) => Convertible.ToSingle(provider);

    string IConvertible.ToString(IFormatProvider? provider) => Held?.ToString(provider) ?? ToString();

    object IConvertible.ToType(Type conversionType, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(conversionType);
        return conversionType.IsInstanceOfType(this) ? this : Convertible.ToType(conversionType, provider);
    }

    ushort IConvertible.ToUInt16(IFormatProvider? provider) => Convertible.ToUInt16(provider);

    uint IConvertible.ToUInt32(IFormatProvider? provider) => Convertible.ToUInt32(provider);

    ulong IConvertible.ToUInt64(IFormatProvider? provider) => Convertible.ToUInt64(provider);
}
