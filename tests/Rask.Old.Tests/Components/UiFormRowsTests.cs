using Rask.Core;
using Rask.Core.Routing;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

/// <summary>A form over a request that takes rows, written with the kit's table: the page's own model stands for the generated one.</summary>
[Route("/ui-request-form/rows")]
public sealed partial class FormRowsPage : Component
{
    /// <summary>The plates the last submit was handed.</summary>
    public static List<string> Stored { get; set; } = [];

    private readonly LineRequest _line = new() { Trucks = [new TruckRow { Plate = "AAA-111", Load = 10 }] };

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(_line).OnSubmit(Save)[f => [
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Plate"], Ui.TableColumn["Load"], Ui.TableColumn[""]],
                    Ui.TableRows[f.Trucks.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[Ui.Input.Bind(() => row.Plate).Id("plate-" + i).InputClass("plate"), Ui.Error.For(() => row.Plate)],
                        Ui.TableCell[Ui.Input.Bind(() => row.Load).Id("load-" + i), Ui.Error.For(() => row.Load)],
                        Ui.TableCell[Ui.Button.Ghost.Sm.Id("remove-" + i).OnClick(() => f.Trucks.Remove(row))["Remove"]]
                    ])]
                ],
                Ui.Button.Id("add-truck").OnClick(() => f.Trucks.Add(new()))["Add a truck"],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];

    private Task Save()
    {
        Stored = [.. _line.Trucks.Select(static t => t.Plate)];
        return Task.CompletedTask;
    }

    /// <summary>The form's model: one list of rows, as the generated one holds a <c>HasMany</c> list.</summary>
    public sealed class LineRequest
    {
        /// <summary>The rows.</summary>
        public List<TruckRow> Trucks { get; set; } = [];
    }

    /// <summary>One row.</summary>
    public sealed class TruckRow
    {
        /// <summary>The truck's plate.</summary>
        public string Plate { get; set; } = "";

        /// <summary>What it carries; empty for a new row.</summary>
        public decimal? Load { get; set; }
    }
}

/// <summary>The rows of a form are added and taken away with the kit's own buttons, each row bound.</summary>
[Collection(FormRowsCollection.Name)]
public sealed class UiFormRowsTests
{
    [Fact]
    public async Task A_row_is_added_empty_and_a_row_taken_away_with_a_button_in_the_form()
    {
        var page = Rendered.Visit("/ui-request-form/rows");

        var read = page.FindAll("input.plate").Count;
        await page.On("#add-truck").Click();
        var added = page.FindAll("input.plate").Count;
        var empty = page.Find("#load-1").Attribute("value");
        await page.On("#remove-0").Click();

        Assert.Equal(1, read);
        Assert.Equal(2, added);
        Assert.True(string.IsNullOrEmpty(empty));
        Assert.Single(page.FindAll("input.plate"));
        Assert.True(string.IsNullOrEmpty(page.Find("#plate-0").Attribute("value")));
    }

    [Fact]
    public async Task A_row_added_is_saved_with_the_rest_and_stays_in_the_form()
    {
        var page = Rendered.Visit("/ui-request-form/rows");

        await page.On("#add-truck").Click();
        await page.On("#plate-1").Change("BBB-222");
        await page.On("#load-1").Change("5");
        await page.On("form").Submit();

        Assert.Equal(["AAA-111", "BBB-222"], FormRowsPage.Stored);
        Assert.Equal("BBB-222", page.Find("#plate-1").Attribute("value"));
    }
}

/// <summary>The rows page keeps what it stores in statics: its tests run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class FormRowsCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "form-rows";
}
