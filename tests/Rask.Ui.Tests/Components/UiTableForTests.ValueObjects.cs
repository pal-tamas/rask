using Rask.Testing;

namespace Rask.UiTests.Components;

// A read face holds the value objects its aggregate holds; a table, a fact and any markup write one for the reader as
// Format writes what it holds.
public partial class UiTableForTests
{
    [Fact]
    public void A_cell_writes_a_value_object_for_the_reader_as_what_it_holds()
    {
        var row = new TankFace { Name = TankName.Create("Kút 1"), Size = TankCapacity.Create(12000), Filled = FilledOn.Create(new DateOnly(2026, 3, 14)) };

        var cells = InHungary(() => Page.Render(() => Ui.TableRow[
            Ui.TableCell.For(() => row.Name), Ui.TableCell.For(() => row.Size), Ui.TableCell.For(() => row.Filled), Ui.TableCell.For(() => row.Spare)
        ]).FindAll("td").Select(td => td.TextContent).ToList());

        Assert.Equal(["Kút 1", "12\u00A0000", "2026. 03. 14.", "–"], cells);
    }

    [Fact]
    public void A_value_object_is_markup_written_for_the_reader_in_a_fact_and_a_cell()
    {
        var size = TankCapacity.Create(24000);
        var name = TankName.Create("Main");

        var html = InHungary(() => Page.Render(() => Ui.Facts[
            Ui.Fact("Size", size), Ui.Fact("Name", name), Ui.Fact("Filled", (FilledOn?)null)
        ]).FindAll("dd").Select(dd => dd.TextContent).ToList());

        Assert.Equal(["24\u00A0000", "Main", "–"], html);
    }

    [Fact]
    public void Format_writes_each_kind_of_value_object_as_the_overload_for_what_it_holds()
    {
        var size = TankCapacity.Create(24000);
        var filled = FilledOn.Create(new DateOnly(2026, 3, 14));

        var written = InHungary(() => (Format.Number(size), Format.Day(filled), Format.Value(TankName.Create("Main")), Format.Value(null)));

        Assert.Equal(("24\u00A0000", "2026. 03. 14.", "Main", ""), written);
    }

    [Fact]
    public void A_value_object_of_one_value_converts_as_the_value_it_holds()
    {
        var size = TankCapacity.Create(24000);
        var filled = FilledOn.Create(new DateOnly(2026, 3, 14));
        var name = TankName.Create("Main");

        var fueled = FueledAt.Create(new DateTime(2026, 3, 14, 9, 30, 0));

        var converted = (Convert.ToDecimal(size, null), Convert.ToDateTime(filled, null), Convert.ToString(name, null), ((IConvertible)size).GetTypeCode());
        var utc = Convert.ToDateTime(fueled, null);

        Assert.Equal((24000m, new DateTime(2026, 3, 14), "Main", TypeCode.Int64), converted);
        Assert.Equal((new DateTime(2026, 3, 14, 9, 30, 0), DateTimeKind.Utc), (utc, utc.Kind)); // a moment converts as its UTC instant
    }

    private sealed class TankFace
    {
        public TankName Name { get; init; } = null!;

        public TankCapacity Size { get; init; } = null!;

        public FilledOn? Filled { get; init; }

        public FilledOn? Spare { get; init; }
    }
}
