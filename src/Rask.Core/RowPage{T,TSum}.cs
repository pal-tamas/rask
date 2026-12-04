namespace Rask;

/// <summary>
///     One page of a list's rows with what a column adds up to over every page — the figure under the table:
///     <c>await shown.Paginate(page, 15, sum: f =&gt; f.Litres.Value)</c>. A pager draws itself from it as from any
///     <see cref="RowPage{T}" />.
/// </summary>
/// <typeparam name="T">A row.</typeparam>
/// <typeparam name="TSum">The number summed.</typeparam>
/// <param name="rows">The page's rows, in the list's order.</param>
/// <param name="total">How many rows the list has in all.</param>
/// <param name="number">Which page this is, counted from one.</param>
/// <param name="size">How many rows a page holds.</param>
/// <param name="sum">What the column adds up to over every row of the list, every page's.</param>
public sealed class RowPage<T, TSum>(IReadOnlyList<T> rows, int total, int number, int size, TSum sum)
    : RowPage<T>(rows, total, number, size)
{
    /// <summary>What the column adds up to over every row of the list, every page's; 0 for none.</summary>
    public TSum Sum { get; } = sum;
}
