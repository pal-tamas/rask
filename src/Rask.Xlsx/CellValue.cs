using System.Globalization;

namespace Rask.Workbooks;

/// <summary>What a cell holds, said in the workbook's own terms: a day, a moment or a number - or a clear refusal.</summary>
internal static class CellValue
{
    /// <summary>
    ///     A raw <see cref="DateTime" /> or <see cref="DateTimeOffset" /> is an instant - in UTC, as time always is in Rask (an
    ///     unspecified <see cref="DateTime" /> too) - written as the clocks of <see cref="Clock.Zone" /> show it, the reader's
    ///     view: a day where that is midnight, else a moment. A <see cref="DateOnly" /> is its day; an <see cref="Xlsx.Moment" />
    ///     or <see cref="Xlsx.Day" /> is a wall-clock time already. A value of the app's own that converts as one value
    ///     (<see cref="IConvertible" />: a value object of one value) is the value it converts as - a number, a text, a day
    ///     or a moment (its UTC instant, written in <see cref="Clock.Zone" /> too). Anything else is as it came.
    /// </summary>
    public static object? Normalize(object? value) => value switch
    {
        DateTime moment => Shown(OnTheWall(new DateTimeOffset(moment.Kind == DateTimeKind.Local ? moment : DateTime.SpecifyKind(moment, DateTimeKind.Utc)))),
        DateOnly day => new Xlsx.Day(day.ToDateTime(TimeOnly.MinValue)),
        DateTimeOffset offset => Shown(OnTheWall(offset)),
        IConvertible held when IsOwn(value) => Held(held),
        _ => value,
    };

    private static DateTime OnTheWall(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Clock.Zone).DateTime;

    private static object Shown(DateTime wallClock) => wallClock.TimeOfDay == TimeSpan.Zero ? new Xlsx.Day(wallClock) : new Xlsx.Moment(wallClock);

    // A type of the app's own, not .NET's (a string, a number, an enum: each already a cell, or refused as one).
    private static bool IsOwn(object value) => value is not Enum && value.GetType().Assembly != typeof(object).Assembly;

    // The one value it converts as, as a cell holds it; one that holds several (TypeCode.Object) is refused as it came.
    private static object? Held(IConvertible held) => held.GetTypeCode() switch
    {
        TypeCode.Empty or TypeCode.DBNull => null,
        TypeCode.Boolean => held.ToBoolean(CultureInfo.InvariantCulture),
        TypeCode.Decimal => held.ToDecimal(CultureInfo.InvariantCulture),
        TypeCode.Double or TypeCode.Single => held.ToDouble(CultureInfo.InvariantCulture),
        TypeCode.SByte or TypeCode.Byte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 =>
            held.ToInt64(CultureInfo.InvariantCulture),
        TypeCode.UInt64 => held.ToUInt64(CultureInfo.InvariantCulture),
        TypeCode.DateTime => Dated(held.ToDateTime(CultureInfo.InvariantCulture)),
        TypeCode.Char or TypeCode.String => held.ToString(CultureInfo.InvariantCulture),
        _ => held,
    };

    // A moment converts as its UTC instant, written in Clock.Zone; a day as its midnight, a date with no zone.
    private static object? Dated(DateTime held) => held.Kind == DateTimeKind.Utc ? Normalize(held) : Shown(held);

    /// <summary>Whether Excel can hold this as a number; a finite float or an integer, never a <see cref="Guid" /> or a <see cref="TimeSpan" />.</summary>
    public static bool IsNumber(object value) => value switch
    {
        sbyte or byte or short or ushort or int or uint or long or ulong => true,
        float single => float.IsFinite(single),
        double number => double.IsFinite(number),
        _ => false,
    };

    public static string Invariant(object number) => ((IFormattable)number).ToString(null, CultureInfo.InvariantCulture);

    // A decimal is written without the zeros it ends in: 3485, not 3485.0000.
    public static string Invariant(decimal number) => (number / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    // Excel counts days from the end of 1899; the time of day is the fraction.
    public static string Serial(DateTime wallClock) => ExcelSerial.From(wallClock).ToString("R", CultureInfo.InvariantCulture);

    public static ArgumentException Refuse(object value) => new(
        value is double or float
            ? "A cell cannot hold NaN or an infinity; Excel has no such number."
            : $"A cell cannot hold a {value.GetType().Name}: give it text, a number, a bool, a DateTime or a DateOnly (or Xlsx.Day, Xlsx.Moment).",
        nameof(value));
}
