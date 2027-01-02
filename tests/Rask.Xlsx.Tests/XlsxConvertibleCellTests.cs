using System.Xml.Linq;

namespace Rask.Xlsx.Tests;

/// <summary>
/// A value of the app's own that converts as one value — .NET's <see cref="IConvertible" />, which every Rask value object
/// of one value is — is the cell of the value it converts as: a number as a number, a day as a date, a moment as a date
/// and time, a text as a text. One that holds several values is refused by its own name.
/// </summary>
public sealed class XlsxConvertibleCellTests
{
    private static readonly XNamespace M = OpenedWorkbook.Main;

    [Fact]
    public void A_value_converting_as_a_number_is_a_number_cell()
    {
        var file = Xlsx.Write("Package", ["Litres", "Km"], [[new Held(TypeCode.Decimal, 41.25m), new Held(TypeCode.Int64, 120_000L)]]);

        var book = new OpenedWorkbook(file);

        Assert.Equal("41.25", book.Cell(1, "A2").Element(M + "v")!.Value);
        Assert.Equal("4", (string?)book.Cell(1, "A2").Attribute("s"));
        Assert.Equal("120000", book.Cell(1, "B2").Element(M + "v")!.Value);
    }

    [Fact]
    public void A_value_converting_as_a_date_and_time_is_a_moment_or_a_day_cell()
    {
        var file = Xlsx.Write(
            "Package",
            ["At", "Day"],
            [[new Held(TypeCode.DateTime, new DateTime(2026, 10, 14, 9, 30, 0)), new Held(TypeCode.DateTime, new DateTime(2026, 10, 14))]]);

        var book = new OpenedWorkbook(file);

        Assert.Equal("1", (string?)book.Cell(1, "A2").Attribute("s"));
        Assert.Equal("2", (string?)book.Cell(1, "B2").Attribute("s"));
        Assert.Equal("46309", book.Cell(1, "B2").Element(M + "v")!.Value);
    }

    [Fact]
    public void A_value_converting_as_a_text_is_a_text_cell()
    {
        var file = Xlsx.Write("Fleet", ["Plate"], [[new Held(TypeCode.String, "ABC-123")]]);

        var book = new OpenedWorkbook(file);

        Assert.Equal("ABC-123", book.Text(1, "A2"));
    }

    [Fact]
    public void A_value_of_several_values_is_refused_by_its_own_name()
    {
        var refused = Assert.Throws<ArgumentException>(() => Xlsx.Write("Fleet", ["Price"], [[new Held(TypeCode.Object, null)]]));

        Assert.Contains(nameof(Held), refused.Message, StringComparison.Ordinal);
    }

    // What a Rask value object is to .NET: a value of the app's own that converts as the one value it holds, or as none.
    private sealed class Held(TypeCode code, object? value) : IConvertible
    {
        public TypeCode GetTypeCode() => code;

        public bool ToBoolean(IFormatProvider? provider) => Convert.ToBoolean(value, provider);

        public byte ToByte(IFormatProvider? provider) => Convert.ToByte(value, provider);

        public char ToChar(IFormatProvider? provider) => Convert.ToChar(value, provider);

        public DateTime ToDateTime(IFormatProvider? provider) => Convert.ToDateTime(value, provider);

        public decimal ToDecimal(IFormatProvider? provider) => Convert.ToDecimal(value, provider);

        public double ToDouble(IFormatProvider? provider) => Convert.ToDouble(value, provider);

        public short ToInt16(IFormatProvider? provider) => Convert.ToInt16(value, provider);

        public int ToInt32(IFormatProvider? provider) => Convert.ToInt32(value, provider);

        public long ToInt64(IFormatProvider? provider) => Convert.ToInt64(value, provider);

        public sbyte ToSByte(IFormatProvider? provider) => Convert.ToSByte(value, provider);

        public float ToSingle(IFormatProvider? provider) => Convert.ToSingle(value, provider);

        public string ToString(IFormatProvider? provider) => Convert.ToString(value, provider) ?? "";

        public object ToType(Type conversionType, IFormatProvider? provider) => Convert.ChangeType(value!, conversionType, provider);

        public ushort ToUInt16(IFormatProvider? provider) => Convert.ToUInt16(value, provider);

        public uint ToUInt32(IFormatProvider? provider) => Convert.ToUInt32(value, provider);

        public ulong ToUInt64(IFormatProvider? provider) => Convert.ToUInt64(value, provider);
    }
}
