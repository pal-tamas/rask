namespace Rask;

/// <summary>
///     Which way a list runs: <c>Supplier.OrderBy(s =&gt; s.Name, SortDirection.Of(Dir))</c>.
/// </summary>
/// <remarks>
///     <see cref="SortDirections.extension(SortDirection).Of(string?)" /> reads the direction a page keeps in its
///     address — <c>desc</c>, as <c>Ui.Table.SortIn</c> writes it; anything else is ascending.
/// </remarks>
public enum SortDirection
{
    /// <summary>Least first: A to Z, oldest first, smallest first.</summary>
    Ascending,

    /// <summary>Greatest first: Z to A, newest first, largest first.</summary>
    Descending,
}
