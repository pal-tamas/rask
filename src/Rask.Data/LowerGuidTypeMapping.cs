using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     A <see cref="Guid" /> in a SQLite <c>TEXT</c> column, written as Rask stores it there: lower case
///     (<see cref="LowerGuidText" />) — every parameter, every literal and every row — where EF Core's own mapping writes
///     upper case.
/// </summary>
/// <remarks>
///     <para>
///         A type mapping rather than a converter on each property, so one rule holds wherever a <see cref="Guid" /> meets
///         the database: a plain <see cref="Guid" /> and a typed id or value object stored as one (their converter ends
///         in a <see cref="Guid" />, which this then writes), a key EF Core compares in a join, the values of a
///         <c>Contains</c>, a <see cref="Guid" /> handed to <c>FromSql</c> or <c>ExecuteSql</c>, and a seed row's literal.
///     </para>
///     <para>
///         Reading needs nothing: SQLite hands the text back and <see cref="Guid" /> parses either case. A
///         <see cref="Guid" /> inside a JSON document is written by the JSON writer, lower case already.
///     </para>
/// </remarks>
internal sealed class LowerGuidTypeMapping : GuidTypeMapping
{
    private const string Text = "TEXT";

    private LowerGuidTypeMapping()
        : base(Text, System.Data.DbType.String)
    {
    }

    private LowerGuidTypeMapping(RelationalTypeMappingParameters parameters)
        : base(parameters)
    {
    }

    /// <summary>The mapping of a bare <see cref="Guid" /> to SQLite's <c>TEXT</c>.</summary>
    internal static LowerGuidTypeMapping Default { get; } = new();

    /// <summary>Whether <paramref name="storeType" /> is the column type this mapping writes: <c>TEXT</c>, or none named.</summary>
    internal static bool Writes(string? storeType) =>
        storeType is null || string.Equals(storeType, Text, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     The converter a writer that binds values itself (Rask's bulk insert) sends a column of this mapping through:
    ///     <paramref name="first" />, the mapping's own, then the lower-case text.
    /// </summary>
    internal static ValueConverter Binding(ValueConverter? first) =>
        first is null ? LowerGuidText.Converter : first.ComposeWith(LowerGuidText.Converter);

    protected override RelationalTypeMapping Clone(RelationalTypeMappingParameters parameters) => new LowerGuidTypeMapping(parameters);

    protected override string GenerateNonNullSqlLiteral(object value) =>
        "'" + ((Guid)value).ToString("D", CultureInfo.InvariantCulture) + "'";

    // The value is in place (converted already, for a typed id) when this runs.
    protected override void ConfigureParameter(DbParameter parameter)
    {
        base.ConfigureParameter(parameter);
        if (parameter.Value is Guid id)
        {
            parameter.Value = id.ToString("D", CultureInfo.InvariantCulture);
        }

        parameter.DbType = System.Data.DbType.String;
    }
}
