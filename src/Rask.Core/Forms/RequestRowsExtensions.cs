namespace Rask.Core.Forms;

/// <summary><c>Add()</c> on a request's own list of rows, as on the one create and update share.</summary>
public static class RequestRowsExtensions
{
    /// <summary>Adds an empty row at the end of a request's list: <c>r.Chips.Add().From = Today()</c>.</summary>
    /// <param name="rows">The list.</param>
    /// <typeparam name="TRow">The request's row.</typeparam>
    /// <returns>The row.</returns>
    public static TRow Add<TRow>(this ICollection<TRow> rows)
        where TRow : class, IUnsetMembers, new()
    {
        ArgumentNullException.ThrowIfNull(rows);
        var row = new TRow();
        rows.Add(row);
        return row;
    }
}
