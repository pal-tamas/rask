namespace Rask;

/// <summary>
///     Which way a list runs — a page's own query parameter, <c>[QueryParam] public SortDirection Dir { get; set; }</c>,
///     kept in the address as <c>?dir=descending</c> (the words of ARIA's <c>aria-sort</c>), and read as it is:
///     <c>Supplier.OrderBy(s =&gt; s.Name, Dir)</c>.
/// </summary>
public enum SortDirection
{
    /// <summary>Least first: A to Z, oldest first, smallest first.</summary>
    Ascending,

    /// <summary>Greatest first: Z to A, newest first, largest first.</summary>
    Descending,
}
