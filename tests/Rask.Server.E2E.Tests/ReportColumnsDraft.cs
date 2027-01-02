using Rask.Core;

#pragma warning disable RASK014 // the tests own the root they re-render; there is no parent to build it
#pragma warning disable RASK019 // a test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     An app's report form, its columns tab as the app writes it: the columns shown, the grouped ones first, each a table row
///     keyed by its column, moved up and down among those of its kind by buttons that are disabled at its ends.
/// </summary>
internal sealed partial class ReportColumnsDraft : Component
{
    internal static readonly string[] Catalogue = ["Km", "Dátum", "Mennyiség", "EO", "Jármű", "Termék"];

    internal List<Column> Columns { get; } = [];

    protected override Component? Render() =>
        Div.Class("space-y-6")[
            Ui.Button.Key("add").OnClick(Add)["Oszlopok hozzáadása"],
            Columns.Count == 0 ? P.Data("empty-list", "")["Még nincs oszlop hozzáadva."] : Table()
        ];

    private Component Table() =>
        Ui.Table.Class("w-full min-w-[48rem]")[
            Ui.TableHeader[
                Ui.TableRow[
                    Ui.TableHead["Oszlop"],
                    Ui.TableHead["Csoport"],
                    Ui.TableHead["Összeg"],
                    Ui.TableHead["Műveletek"]
                ]
            ],
            Ui.TableBody[
                Columns.Select(column => Ui.TableRow.Key("column-" + column.Id)[
                    Ui.TableCell[column.Name],
                    Ui.TableCell[column.Groupable ? Tick(column.Group, _ => ToggleGroup(column), "Csoport: " + column.Name) : null],
                    Ui.TableCell[column.Summable ? Tick(column.Sum, on => column.Sum = on, "Összeg: " + column.Name) : null],
                    Ui.TableCell[
                        Div.Class("flex justify-end gap-1")[
                            Ui.Button.Key("up").Ghost.Size(Ui.ButtonSize.IconSm).Aria("label", "Feljebb: " + column.Name)
                                .Disabled(IsFirst(column)).OnClick(() => Swap(column, -1))["↑"],
                            Ui.Button.Key("down").Ghost.Size(Ui.ButtonSize.IconSm).Aria("label", "Lejjebb: " + column.Name)
                                .Disabled(IsLast(column)).OnClick(() => Swap(column, 1))["↓"],
                            Ui.Button.Key("remove").Ghost.Size(Ui.ButtonSize.IconSm).Aria("label", "Törlés: " + column.Name)
                                .OnClick(() => Columns.RemoveAll(other => other.Id == column.Id))["×"]
                        ]
                    ]
                ]).ToList()
            ]
        ];

    private static Component Tick(bool on, Action<bool> tick, string name) =>
        Ui.Checkbox.Checked(on).OnCheckedChange(tick).Aria("label", name);

    private void Add()
    {
        Columns.AddRange(Catalogue.Select((name, id) => new Column(id + 1, name)));
        Arrange();
    }

    private void ToggleGroup(Column column)
    {
        column.Group = !column.Group;
        Arrange();
    }

    private bool IsFirst(Column column) => Columns.FirstOrDefault(other => other.Group == column.Group) == column;

    private bool IsLast(Column column) => Columns.LastOrDefault(other => other.Group == column.Group) == column;

    private void Swap(Column column, int by)
    {
        var kind = Columns.Where(other => other.Group == column.Group).ToList();
        var at = kind.IndexOf(column);
        if (at + by < 0 || at + by >= kind.Count)
        {
            return;
        }

        var neighbour = kind[at + by];
        (Columns[Columns.IndexOf(column)], Columns[Columns.IndexOf(neighbour)]) = (neighbour, column);
    }

    private void Arrange()
    {
        var arranged = Columns.Where(static c => c.Group).Concat(Columns.Where(static c => !c.Group)).ToList();
        Columns.Clear();
        Columns.AddRange(arranged);
    }

    internal sealed class Column(int id, string name)
    {
        internal int Id { get; } = id;

        internal string Name { get; } = name;

        internal bool Groupable => Name is "Jármű" or "Termék";

        internal bool Summable => Name is "Mennyiség" or "EO";

        internal bool Group { get; set; }

        internal bool Sum { get; set; }
    }
}
