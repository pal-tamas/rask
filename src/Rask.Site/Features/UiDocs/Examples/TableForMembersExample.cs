using System.ComponentModel.DataAnnotations;

namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class TableForMembersExample : Component
{
    private static readonly Yard[] Yards =
    [
        new() { Name = "North yard", Size = 12000, Stock = 8450.5m, Package = Package.Box, Inspected = new DateOnly(2026, 3, 14), Shared = true },
        new() { Name = "Depot B", Size = 5000, Stock = 1200m, Package = Package.Tube, Shared = false, Code = "T-7" },
    ];

    protected override Component? Render() =>
        Ui.Table.Id("ui-yards")[
            Ui.TableColumns[
                // Each heading is the member's [Display(Name)]; a number keeps to the end; Code is [ScaffoldColumn(false)].
                Ui.TableColumn.For<Yard>(t => t.Name),
                Ui.TableColumn.For<Yard>(t => t.Package),
                Ui.TableColumn.For<Yard>(t => t.Size),
                Ui.TableColumn.For<Yard>(t => t.Stock),
                Ui.TableColumn.For<Yard>(t => t.Inspected),
                Ui.TableColumn.For<Yard>(t => t.Shared),
                Ui.TableColumn.For<Yard>(t => t.Code)
            ],
            Ui.TableRows[Yards.Select(yard => Ui.TableRow.Key(yard.Name)[
                // Each cell is the value written for the reader: the format, the enum's label, "–" for none, Yes or No.
                Ui.TableCell.For(() => yard.Name).Variant(Ui.TableCellVariant.Strong),
                Ui.TableCell.For(() => yard.Package),
                Ui.TableCell.For(() => yard.Size),
                Ui.TableCell.For(() => yard.Stock),
                Ui.TableCell.For(() => yard.Inspected),
                Ui.TableCell.For(() => yard.Shared),
                Ui.TableCell.For(() => yard.Code)
            ])]
        ];

    public enum Package
    {
        Box,

        [Display(Name = "Tube (large)")]
        Tube,
    }

    // An ordinary row: the attributes say how a list names and writes each member.
    public sealed class Yard
    {
        [Display(Name = "Yard")]
        public string Name { get; init; } = "";

        [Display(Name = "Package")]
        public Package Package { get; init; }

        [Display(Name = "Size (L)")]
        public int Size { get; init; }

        [Display(Name = "In stock (L)")]
        [DisplayFormat(DataFormatString = "{0:N1}")]
        public decimal Stock { get; init; }

        [Display(Name = "Inspected")]
        [DisplayFormat(NullDisplayText = "not yet")]
        public DateOnly? Inspected { get; init; }

        [Display(Name = "Shared")]
        public bool Shared { get; init; }

        [ScaffoldColumn(false)]
        public string? Code { get; init; }
    }
}
