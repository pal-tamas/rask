using System.Diagnostics.CodeAnalysis;

namespace Rask;

/// <summary>What the columns of a <c>Ui.DataTable</c> are written with: <c>[t => [t.Column(p => p.Name), …]]</c>.</summary>
/// <typeparam name="TRow">A row.</typeparam>
[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "They are read off the table's own name for its rows: t.Column(…).")]
public sealed class DataTableColumns<TRow>
{
    internal DataTableColumns()
    {
    }

    /// <summary>A member of the row: its display name over it, its value as people read it, a number at the end of the column.</summary>
    /// <param name="member">The member: <c>p => p.Weight</c>.</param>
    /// <returns>The column.</returns>
    public DataTableColumn<TRow> Column(Expression<Func<TRow, object?>> member)
    {
        var text = MemberText.Of(member);
        return new DataTableColumn<TRow>(text, member.Compile()) { Name = text.Label };
    }

    /// <summary>A column that is drawn: its heading, and what each row shows.</summary>
    /// <param name="heading">The words over it.</param>
    /// <param name="cell">Draws a row's cell.</param>
    /// <returns>The column.</returns>
    public DataTableColumn<TRow> Column(string heading, Func<TRow, Component?> cell) => new(heading, heading, cell) { Name = heading };

    /// <summary>A box in front of each row, and one over them for the page's rows.</summary>
    /// <typeparam name="TKey">What names a row.</typeparam>
    /// <param name="chosen">The rows chosen, kept by the page: a press adds to it or takes away.</param>
    /// <param name="key">What names a row: <c>p => p.Id</c>.</param>
    /// <returns>The column.</returns>
    public DataTableColumn<TRow> Select<TKey>(ISet<TKey> chosen, Func<TRow, TKey> key)
    {
        return new DataTableColumn<TRow>("#select", null, Box)
        {
            IsChosen = row => chosen.Contains(key(row)),
            HeadingOver = rows => Ui.Checkbox.Checked(rows.Count > 0 && rows.All(row => chosen.Contains(key(row))))
                .Aria(("label", RaskStrings.Get(RaskString.DataTableSelectAll, "Select all"))).OnCheckedChange(on => Take(rows.Select(key), on)),
        };

        Component Box(TRow row) => Ui.Checkbox.Checked(chosen.Contains(key(row)))
            .Aria(("label", RaskStrings.Get(RaskString.DataTableSelectRow, "Select row"))).OnCheckedChange(on => Take([key(row)], on));

        void Take(IEnumerable<TKey> keys, bool on)
        {
            if (on)
            {
                chosen.UnionWith(keys);
            }
            else
            {
                chosen.ExceptWith(keys);
            }
        }
    }

    /// <summary>The menu at a row's end.</summary>
    /// <param name="items">Its items: <c>Ui.DropdownMenuItem</c>s and separators.</param>
    /// <returns>The column.</returns>
    public DataTableColumn<TRow> Actions(Func<TRow, IEnumerable<Component?>> items) =>
        new DataTableColumn<TRow>("#actions", null, row => Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconXs.Aria("label", RaskStrings.Get(RaskString.DataTableOpenMenu, "Open menu"))[Lucide.Ellipsis]],
            Ui.DropdownMenuContent.Align(Ui.Align.End)[items(row)]
        ]).End();
}
