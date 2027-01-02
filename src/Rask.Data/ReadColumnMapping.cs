namespace Rask.Data;

/// <summary>One member of a read face — a column, or a value object kept as itself — and where it comes from on the write model.</summary>
/// <param name="member">The property on the read face — <c>Total</c>.</param>
/// <param name="path">
///     The dotted path to it on the write model — <c>Total</c> — used to find what EF actually decided.
/// </param>
/// <param name="columnName">
///     The column the convention says it lands on. The mirror overrides this wherever the write model
///     disagrees, so it only decides for a property the write model has nothing to say about.
/// </param>
/// <param name="whole">
///     Whether it is a value object of several values — <c>Money Total</c> — mapped as the complex property the write model
///     maps it to, its columns and conversions mirrored one by one.
/// </param>
public sealed class ReadColumnMapping(string member, string path, string columnName, bool whole = false)
{
    /// <summary>The property on the read face.</summary>
    public string Member { get; } = member;

    /// <summary>The dotted path to the same value on the write model.</summary>
    public string Path { get; } = path;

    /// <summary>The column name the convention derives.</summary>
    public string ColumnName { get; } = columnName;

    /// <summary>Whether it is a value object of several values, mapped as a complex property.</summary>
    public bool Whole { get; } = whole;
}
