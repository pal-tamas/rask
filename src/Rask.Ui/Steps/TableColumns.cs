namespace Rask;

/// <summary>How many columns the table a body is drawn in has: what the body's one-cell rows span.</summary>
internal sealed record TableColumns(int Count)
{
    /// <summary>The columns of the first row of the header a table is written with: the sum of what its heads and cells span.</summary>
    internal static int Of(IEnumerable<Component?>? children)
    {
        var header = (children ?? []).OfType<UiTableHeader>().FirstOrDefault();
        var row = header?.Children?.OfType<UiTableRow>().FirstOrDefault();
        return row?.Children?.Sum(static cell => cell switch { UiTableHead head => head.ColSpan ?? 1, UiTableCell data => data.ColSpan ?? 1, null => 0, _ => 1 }) ?? 0;
    }
}
