using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Routing;
using Rask.UiTests.Components;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Live;

/// <summary>
///     TA's vehicle form: a select of the vehicle's group, then a row per chip, each with a select of the company it fuels
///     for — two tables' rows, answered at once as a SQLite read is.
/// </summary>
[Route("/ui-operation-form/vehicle-chips")]
public sealed partial class OperationFormVehicleChipsPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            OperationForms.Of<VehicleInput>(
                "vehicle",
                static _ => Task.FromResult<VehicleInput?>(new VehicleInput()),
                static (_, _) => Task.CompletedTask,
                static () => true)[f => [
                    Div.Id("group")[Ui.Field[Ui.Label["Group"],
                        Ui.Select.Bind(() => f.Group).Choices(new InMemoryChoices<UiTypedGroupId>("Group", 3, n => new UiTypedGroupId(n)))]],
                    Ui.Button.Id("add").OnClick(() => f.Chips.Add(new ChipRow()))["Add"],
                    Ui.Table[
                        Ui.TableColumns[Ui.TableColumn["Company"]],
                        Ui.TableRows[f.Chips.Select((row, i) => Ui.TableRow.Key(i)[
                            Ui.TableCell[Div.Id("company-" + i)[Ui.Field[
                                Ui.Select.Key(i + "-Company").Bind(() => row.Company)
                                    .Choices(new InMemoryChoices<UiTypedCompanyId>("Company", 3, n => new UiTypedCompanyId(n))).Clearable(false)]]]
                        ])]
                    ],
                    Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
                ]]
        ];

    /// <summary>The form's model: a vehicle and its chips.</summary>
    public sealed class VehicleInput
    {
        /// <summary>The vehicle's group.</summary>
        public UiTypedGroupId? Group { get; set; } = new UiTypedGroupId(1);

        /// <summary>Its chips.</summary>
        public List<ChipRow> Chips { get; set; } = [new ChipRow()];
    }

    /// <summary>A chip: the company it fuels for.</summary>
    public sealed class ChipRow
    {
        /// <summary>The company.</summary>
        public UiTypedCompanyId? Company { get; set; } = new UiTypedCompanyId(1);
    }
}

/// <summary>A form's select and its rows' selects, each over a table of its own, never offer each other's rows.</summary>
public sealed class OperationFormRowsOfTheirOwnTests
{
    private static string[] Rows(Rendered page, string within) =>
        [.. page.FindAll(within + " [role=\"option\"]").Select(row => row.TextContent.Trim())];

    [Fact]
    public async Task The_group_select_keeps_its_own_rows_beside_rows_of_company_selects()
    {
        var page = Rendered.Visit("/ui-operation-form/vehicle-chips");

        await page.On("#add").Click();
        await page.On("#add").Click();

        Assert.Equal(["Group 1", "Group 2", "Group 3"], Rows(page, "#group"));
        Assert.Equal(["Company 1", "Company 2", "Company 3"], Rows(page, "#company-2"));
    }
}
