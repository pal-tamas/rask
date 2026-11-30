namespace Rask;

/// <summary>Reads a <see cref="SortDirection" /> from the text a page keeps it in: <c>SortDirection.Of(Dir)</c>.</summary>
public static class SortDirections
{
    /// <summary>The word a descending list is kept under in an address: <c>?dir=desc</c>.</summary>
    private const string Descending = "desc";

    extension(SortDirection)
    {
        /// <summary>
        ///     The direction <paramref name="direction" /> names: <see cref="SortDirection.Descending" /> for <c>desc</c>
        ///     (in any case, spaces aside), as a table's <c>SortIn</c> writes it, and <see cref="SortDirection.Ascending" />
        ///     for anything else — none at all included, so a list with no direction in its address runs ascending.
        /// </summary>
        /// <param name="direction">The text the page read: <c>[QueryParam("dir")] string? Dir</c>.</param>
        /// <returns>The direction.</returns>
        public static SortDirection Of(string? direction) =>
            string.Equals(direction?.Trim(), Descending, StringComparison.OrdinalIgnoreCase)
                ? SortDirection.Descending
                : SortDirection.Ascending;
    }
}
