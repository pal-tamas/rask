using Rask.Core;
using Rask.Core.Routing;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Live;

/// <summary>
///     A form over rows, each row picking from the same options in a select of its own: the
///     options of every row are keyed alike, by the id they offer.
/// </summary>
[Route("/ui-request-form/package-rows")]
public sealed partial class FormPackageRowsPage : Component
{
    /// <summary>The packages every row offers, keyed by the same ids in each.</summary>
    public static readonly (string Id, string Name)[] Packages = [("box", "Box"), ("tube", "Tube"), ("gas", "Gas")];

    /// <summary>What the last save wrote, a package per row.</summary>
    public static IReadOnlyList<string?> Saved { get; set; } = [];

    private readonly YardRequest _yards = new() { Yards = [new YardRow(), new YardRow()] };

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(_yards).OnSubmit(Save)[f => [
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Package"]],
                    Ui.TableRows[f.Yards.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[Div.Id("package-" + i)[
                            Ui.Select.Bind(() => row.Package).Listbox.Placeholder("Choose…")[
                                Packages.Select(package => Ui.SelectOption.Key(package.Id).Value(package.Id)[package.Name])
                            ]
                        ]]
                    ])]
                ],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];

    private Task Save()
    {
        Saved = [.. _yards.Yards.Select(static yard => yard.Package)];
        return Task.CompletedTask;
    }

    /// <summary>The form's model: the rows.</summary>
    public sealed class YardRequest
    {
        /// <summary>The rows.</summary>
        public List<YardRow> Yards { get; set; } = [];
    }

    /// <summary>One row: the package its yard holds.</summary>
    public sealed class YardRow
    {
        /// <summary>The package's id; none until one is picked.</summary>
        public string? Package { get; set; }
    }
}

/// <summary>Each row's select of a form over rows keeps its own pick, however the rows' picks follow one another.</summary>
public sealed class FormRowPicksTests
{
    private static string[] Shown(Rendered page) => [page.TextOf("#package-0 [data-ui-select-button]"), page.TextOf("#package-1 [data-ui-select-button]")];

    [Fact]
    public async Task Picks_that_cross_between_two_rows_offering_the_same_ids_leave_each_row_its_own()
    {
        var page = Rendered.Visit("/ui-request-form/package-rows");

        var said = new List<string[]>();
        foreach (var (row, package) in new[] { (0, "Box"), (1, "Tube"), (0, "Tube"), (0, "Box") })
        {
            await HeldList.PickIn(page, "#package-" + row, package);
            said.Add(Shown(page));
        }

        await page.On("form").Submit();

        Assert.Equal(
            [["Box", "Choose…"], ["Box", "Tube"], ["Tube", "Tube"], ["Box", "Tube"]],
            said);
        Assert.Equal(["box", "tube"], FormPackageRowsPage.Saved);
    }
}
