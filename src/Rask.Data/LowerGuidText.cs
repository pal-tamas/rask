using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     A <see cref="Guid" /> as the text Rask stores it in on SQLite: the 36 characters of <c>D</c>, lower case — what
///     <see cref="Guid.ToString()" /> prints and PostgreSQL's <c>uuid::text</c> writes, so a version-7 id still sorts by time.
/// </summary>
/// <remarks>
///     No value generator rides on it (EF Core's own <c>GuidToStringConverter</c> brings a sequential one): a key EF Core
///     generates is still made as the <see cref="Guid" /> it is.
/// </remarks>
internal sealed class LowerGuidText : ValueConverter<Guid, string>
{
    private LowerGuidText()
        : base(
            static id => id.ToString("D", CultureInfo.InvariantCulture),
            static text => Guid.Parse(text, CultureInfo.InvariantCulture))
    {
    }

    /// <summary>The one instance: it holds nothing.</summary>
    internal static LowerGuidText Converter { get; } = new();
}
