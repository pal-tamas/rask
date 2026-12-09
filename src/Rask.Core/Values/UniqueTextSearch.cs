namespace Rask.Values;

/// <summary>
///     A unique text's search, as the text's own: <c>Driver.Where(d =&gt; d.Name.Contains(typed))</c> on a
///     <c>Unique&lt;DriverName&gt;</c> is the column's <c>LIKE</c>, no <c>.Value</c> written.
/// </summary>
/// <remarks>Compared character by character in memory; in a query the column's collation decides, as a text column's does.</remarks>
public static class UniqueTextSearch
{
    /// <summary>Whether the text holds <paramref name="value" />.</summary>
    /// <typeparam name="T">The text.</typeparam>
    /// <param name="text">The unique text.</param>
    /// <param name="value">The text looked for.</param>
    /// <returns>Whether it is in the text.</returns>
    public static bool Contains<T>(this Unique<T> text, string value)
        where T : Text
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(value);
        return text.Value.Value.Contains(value, StringComparison.Ordinal);
    }

    /// <summary>Whether the text starts with <paramref name="value" />.</summary>
    /// <typeparam name="T">The text.</typeparam>
    /// <param name="text">The unique text.</param>
    /// <param name="value">The start looked for.</param>
    /// <returns>Whether the text starts with it.</returns>
    public static bool StartsWith<T>(this Unique<T> text, string value)
        where T : Text
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(value);
        return text.Value.Value.StartsWith(value, StringComparison.Ordinal);
    }

    /// <summary>Whether the text ends with <paramref name="value" />.</summary>
    /// <typeparam name="T">The text.</typeparam>
    /// <param name="text">The unique text.</param>
    /// <param name="value">The end looked for.</param>
    /// <returns>Whether the text ends with it.</returns>
    public static bool EndsWith<T>(this Unique<T> text, string value)
        where T : Text
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(value);
        return text.Value.Value.EndsWith(value, StringComparison.Ordinal);
    }
}
