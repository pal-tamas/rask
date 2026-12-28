using Rask.Core;
using Rask.Core.Routing;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Live;

/// <summary>
///     A form over rows, each row picking from the same options in a select of its own: the
///     options of every row are keyed alike, by the id they offer.
/// </summary>
[Route("/ui-request-form/fuel-rows")]
public sealed partial class FormFuelRowsPage : Component
{
    /// <summary>The fuels every row offers, keyed by the same ids in each.</summary>
    public static readonly (string Id, string Name)[] Fuels = [("diesel", "Diesel"), ("petrol", "Petrol"), ("gas", "Gas")];

    /// <summary>What the last save wrote, a fuel per row.</summary>
    public static IReadOnlyList<string?> Saved { get; set; } = [];

    private readonly TankRequest _tanks = new() { Tanks = [new TankRow(), new TankRow()] };

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(_tanks).OnSubmit(Save)[f => [
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Fuel"]],
                    Ui.TableRows[f.Tanks.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[Div.Id("fuel-" + i)[
                            Ui.Select.Bind(() => row.Fuel).Listbox.Placeholder("Choose…")[
                                Fuels.Select(fuel => Ui.SelectOption.Key(fuel.Id).Value(fuel.Id)[fuel.Name])
                            ]
                        ]]
                    ])]
                ],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];

    private Task Save()
    {
        Saved = [.. _tanks.Tanks.Select(static tank => tank.Fuel)];
        return Task.CompletedTask;
    }

    /// <summary>The form's model: the rows.</summary>
    public sealed class TankRequest
    {
        /// <summary>The rows.</summary>
        public List<TankRow> Tanks { get; set; } = [];
    }

    /// <summary>One row: the fuel its tank holds.</summary>
    public sealed class TankRow
    {
        /// <summary>The fuel's id; none until one is picked.</summary>
        public string? Fuel { get; set; }
    }
}

/// <summary>Each row's select of a form over rows keeps its own pick, however the rows' picks follow one another.</summary>
public sealed class FormRowPicksTests
{
    private static string[] Shown(Rendered page) => [page.TextOf("#fuel-0 [data-ui-select-button]"), page.TextOf("#fuel-1 [data-ui-select-button]")];

    [Fact]
    public async Task Picks_that_cross_between_two_rows_offering_the_same_ids_leave_each_row_its_own()
    {
        var page = Rendered.Visit("/ui-request-form/fuel-rows");

        var said = new List<string[]>();
        foreach (var (row, fuel) in new[] { (0, "Diesel"), (1, "Petrol"), (0, "Petrol"), (0, "Diesel") })
        {
            await HeldList.PickIn(page, "#fuel-" + row, fuel);
            said.Add(Shown(page));
        }

        await page.On("form").Submit();

        Assert.Equal(
            [["Diesel", "Choose…"], ["Diesel", "Petrol"], ["Petrol", "Petrol"], ["Diesel", "Petrol"]],
            said);
        Assert.Equal(["diesel", "petrol"], FormFuelRowsPage.Saved);
    }
}
