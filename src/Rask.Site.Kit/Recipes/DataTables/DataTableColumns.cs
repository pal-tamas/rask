using System.Linq.Expressions;

namespace Rask.Site.Kit;

/// <summary>What the columns are written with: <c>[t => [t.Column(p => p.Name), …]]</c>.</summary>
public sealed class DataTableColumns<TRow>
{
    /// <summary>A member of the row: its display name over it, its value as people read it, a number at the end of the column.</summary>
    public DataTableColumn<TRow> Column(Expression<Func<TRow, object?>> member)
    {
        var text = DataTableText.Of(member);
        var value = member.Compile();
        return new DataTableColumn<TRow>(text.Name, text.Label, row => DataTableText.Of(value(row))) { Name = text.Label, Value = value, Classes = text.IsNumber ? "text-end" : null };
    }

    /// <summary>A column that is drawn: its heading, and what each row shows.</summary>
    public DataTableColumn<TRow> Column(string heading, Func<TRow, Component?> cell) => new(heading, heading, cell) { Name = heading };

    /// <summary>A box in front of each row, and one over them for the page's rows. The page keeps the keys chosen.</summary>
    public DataTableColumn<TRow> Select<TKey>(ISet<TKey> chosen, Func<TRow, TKey> key)
    {
        return new DataTableColumn<TRow>("#select", null, row =>
            Ui.Checkbox.Checked(chosen.Contains(key(row))).Aria(("label", DataTableWords.SelectRow)).OnCheckedChange(on => Take([row], on)))
        {
            IsChosen = row => chosen.Contains(key(row)),
            HeadingOver = rows =>
            {
                var count = rows.Count(row => chosen.Contains(key(row)));
                return Ui.Checkbox.Checked(count > 0 && count == rows.Count).Indeterminate(count > 0 && count < rows.Count)
                    .Aria(("label", DataTableWords.SelectAll)).OnCheckedChange(on => Take(rows, on));
            },
        };

        void Take(IEnumerable<TRow> rows, bool on)
        {
            if (on)
            {
                chosen.UnionWith(rows.Select(key));
            }
            else
            {
                chosen.ExceptWith(rows.Select(key));
            }
        }
    }

    /// <summary>The menu at a row's end: <c>Ui.DropdownMenuItem</c>s and separators.</summary>
    public DataTableColumn<TRow> Actions(Func<TRow, IEnumerable<Component?>> items) =>
        new("#actions", null, row => Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconXs.Aria("label", DataTableWords.OpenMenu)[Lucide.Ellipsis]],
            Ui.DropdownMenuContent.Align(Ui.Align.End)[items(row)]
        ])
        { Classes = "text-end" };
}
