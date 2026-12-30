namespace Rask;

/// <summary>What a page asks of the rows it offers, beside handing them to a picker.</summary>
public static class ChoiceRows
{
    /// <summary>
    ///     The words of the row that holds <paramref name="id" />: <c>years.Name(filter.Year)</c> says beside a list what was picked from it, in the list's own words.
    /// </summary>
    /// <param name="rows">The rows, as a picker is handed them.</param>
    /// <param name="id">The id picked.</param>
    /// <typeparam name="TKey">The id's type.</typeparam>
    /// <returns>The row's text; null for no id, or one no row holds.</returns>
    public static string? Name<TKey>(this IEnumerable<ChoiceRow<TKey>> rows, TKey? id)
        where TKey : struct =>
        id is { } held ? Find(rows, held) : null;

    /// <summary>The words of the row that holds <paramref name="key" />, where keys are text or value objects.</summary>
    /// <param name="rows">The rows, as a picker is handed them.</param>
    /// <param name="key">The id picked.</param>
    /// <typeparam name="TKey">The id's type.</typeparam>
    /// <returns>The row's text; null for no id, or one no row holds.</returns>
    public static string? Name<TKey>(this IEnumerable<ChoiceRow<TKey>> rows, TKey? key)
        where TKey : class =>
        key is null ? null : Find(rows, key);

    private static string? Find<TKey>(IEnumerable<ChoiceRow<TKey>> rows, TKey id)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Where(row => EqualityComparer<TKey>.Default.Equals(row.Id, id)).Select(static row => row.Text).FirstOrDefault();
    }
}
