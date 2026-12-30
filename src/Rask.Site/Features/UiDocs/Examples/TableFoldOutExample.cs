namespace Rask.Site.Features.UiDocs.Examples;

// An aisle's row folds out a row of its own beneath it: one cell across all three columns, ColSpan(3).
public sealed partial class TableFoldOutExample : Component
{
    private static readonly (string Name, string Package, string Shelves)[] Aisles =
    [
        ("Aisle 1", "Box", "Shelf 1 · 2,340 parcels this month, Shelf 2 · 1,108 parcels this month"),
        ("Aisle 2", "Bag", "Shelf 3 · 412 parcels this month"),
    ];

    private readonly HashSet<string> _open = [with(StringComparer.Ordinal), "Aisle 1"];

    protected override Component? Render() =>
        Ui.Table.Id("utf-aisles").ContainerClass("min-w-0")[
            Ui.TableColumns[Ui.TableColumn.Class("w-12")[Span.Class("sr-only")["Details"]], Ui.TableColumn["Aisle"], Ui.TableColumn["Package"]],
            Ui.TableRows[Aisles.SelectMany(Rows)]
        ];

    private IEnumerable<Component> Rows((string Name, string Package, string Shelves) aisle)
    {
        var open = _open.Contains(aisle.Name);
        yield return Ui.TableRow.Key(aisle.Name)[
            Ui.TableCell.Class("py-0")[
                Ui.Button.Key("fold").Ghost.Sm.Square(true).Icon(Ui.IconName.ChevronDown).Class(open ? null : "-rotate-90")
                    .Tooltip(open ? "Hide shelves" : "Show shelves").AriaExpanded(open)
                    .OnClick(() => { if (!_open.Remove(aisle.Name)) { _open.Add(aisle.Name); } })
            ],
            Ui.TableCell.Variant(Ui.TableCellVariant.Strong)[aisle.Name],
            Ui.TableCell[aisle.Package]
        ];

        if (open)
        {
            yield return Ui.TableRow.Key(aisle.Name + "-shelves")[
                Ui.TableCell.ColSpan(3).Class("bg-zinc-50 dark:bg-zinc-800/50")[Div.Class("ps-15 whitespace-normal")[aisle.Shelves]]
            ];
        }
    }
}
