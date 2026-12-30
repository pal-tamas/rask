namespace Rask.Old;

/// <summary>A sortable heading of a list page's table, named by the member of the page's sort enum it sorts by.</summary>
public static class UiTableColumnSorting
{
    /// <summary>
    ///     Makes the heading sortable by <paramref name="column" />, the member of the list's sort enum the page keeps in
    ///     its address: <c>Ui.TableColumn.Sortable(DriverSort.Name)["Name"]</c> under
    ///     <c>Ui.Table.SortIn(Sort, Dir)</c>. A press sorts the list by it, and the heading shows when the list is.
    /// </summary>
    /// <typeparam name="TSort">The page's enum of the list's sortable columns.</typeparam>
    /// <param name="heading">The heading.</param>
    /// <param name="column">The column it sorts by.</param>
    /// <returns>The heading.</returns>
    public static UiTableColumn Sortable<TSort>(this UiTableColumn heading, TSort column)
        where TSort : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(heading);
        heading.SortsBy = column;

        // Through the generated step, not the property: a step the chain does not record is reset when the chain
        // settles, and the heading would draw no sort button.
        return heading.Sortable();
    }
}
