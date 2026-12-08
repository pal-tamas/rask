using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Rask.Data;

/// <summary>
///     Two rows' values for a unique rule, compared in memory as the store compares them: text in the app's collation —
///     case aside — where a Rask provider carries the app's language, case aside on SQL Server, as it is elsewhere.
/// </summary>
/// <remarks>
///     What tells two rows of one save apart before either is stored (<see cref="UniqueRulesOfSave" />), and which of the rows
///     a refused save wrote the database's index found twice (<see cref="UniqueViolation" />).
/// </remarks>
internal sealed class SavedValues : IEqualityComparer<object?[]>
{
    private readonly CompareInfo? _text;
    private readonly CompareOptions _options;

    private SavedValues(CompareInfo? text, CompareOptions options) => (_text, _options) = (text, options);

    /// <summary>How <paramref name="context" />'s store compares the values of a unique rule.</summary>
    internal static SavedValues For(DbContext context)
    {
        if (context.GetService<IDbContextOptions>().Extensions.OfType<IAppTextCulture>().FirstOrDefault() is { } carrier)
        {
            return new SavedValues(TextCollation.For(carrier.TextCulture).Culture.CompareInfo, TextCollation.Options);
        }

        // A SQL Server database compares by its own collation, case-insensitive unless it was made otherwise.
        return string.Equals(context.Database.ProviderName, ProviderNames.SqlServer, StringComparison.Ordinal)
            ? new SavedValues(CultureInfo.InvariantCulture.CompareInfo, CompareOptions.IgnoreCase)
            : new SavedValues(null, CompareOptions.None);
    }

    /// <inheritdoc />
    public bool Equals(object?[]? x, object?[]? y)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null || x.Length != y.Length)
        {
            return false;
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (!Same(x[i], y[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public int GetHashCode(object?[] obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var hash = new HashCode();
        foreach (var value in obj)
        {
            hash.Add(value is string text && _text is not null ? _text.GetHashCode(text, _options) : value?.GetHashCode() ?? 0);
        }

        return hash.ToHashCode();
    }

    private bool Same(object? x, object? y) =>
        x is string a && y is string b && _text is not null
            ? _text.Compare(a, b, _options) == 0
            : object.Equals(x, y);
}
