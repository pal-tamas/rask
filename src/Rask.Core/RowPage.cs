namespace Rask;

/// <summary>
///     One page of a list's rows, and where it is in the list: how many rows there are in all, which page this is and
///     how many a page holds — what <c>await Supplier.OrderBy(s =&gt; s.Name).Paginate(page, 15)</c> hands back.
/// </summary>
/// <remarks>
///     A pager draws itself from it as it is: <c>Ui.Pagination.Paginator(shown)</c>, or the total alone with
///     <c>Ui.Table.PageIn("page", shown.Total)</c>.
/// </remarks>
/// <typeparam name="T">A row.</typeparam>
/// <param name="rows">The page's rows, in the list's order.</param>
/// <param name="total">How many rows the list has in all, this page's and every other page's.</param>
/// <param name="number">Which page this is, counted from one.</param>
/// <param name="size">How many rows a page holds.</param>
public sealed class RowPage<T>(IReadOnlyList<T> rows, int total, int number, int size)
{
    /// <summary>The page's rows, in the list's order.</summary>
    public IReadOnlyList<T> Rows { get; } = rows ?? throw new ArgumentNullException(nameof(rows));

    /// <summary>How many rows the list has in all, never fewer than none.</summary>
    public int Total { get; } = Math.Max(0, total);

    /// <summary>Which page this is, counted from one.</summary>
    public int Number { get; } = Math.Max(1, number);

    /// <summary>How many rows a page holds, at least one.</summary>
    public int Size { get; } = Math.Max(1, size);

    /// <summary>The same page with each row made into another, as LINQ's <c>Select</c>: <c>page.Select(chip =&gt; new ChipRow(chip))</c>. The total and the place are kept.</summary>
    /// <typeparam name="TRow">What a row is made into.</typeparam>
    /// <param name="selector">Makes it.</param>
    /// <returns>The page of what they were made into.</returns>
    public RowPage<TRow> Select<TRow>(Func<T, TRow> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return new RowPage<TRow>([.. Rows.Select(selector)], Total, Number, Size);
    }
}
