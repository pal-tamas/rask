using Rask.Core;
using Rask.Core.Routing;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

/// <summary>A new record's form over rows that opens with one row ready, set on the request the page holds: <c>new() { Shelves = [new()] }</c>.</summary>
[Route("/ui-request-form/starting")]
public sealed partial class FormStartingPage : Component
{
    /// <summary>How many shelves the last save was handed.</summary>
    public static int Saved { get; set; }

    private readonly YardRequest _yard = new() { Shelves = [new()] };

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(_yard).OnSubmit(Save)[f => [
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Number"]],
                    Ui.TableRows[f.Shelves.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[Ui.Input.Bind(() => row.Number).Id("number-" + i).InputClass("number")]
                    ])]
                ],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];

    private Task Save()
    {
        Saved = _yard.Shelves.Count;
        return Task.CompletedTask;
    }

    /// <summary>The form's model: a yard's shelves as rows, each of which must say its number.</summary>
    public sealed class YardRequest : IRules
    {
        /// <summary>The rows.</summary>
        public List<ShelfRow> Shelves { get; set; } = [];

        /// <inheritdoc />
        public async IAsyncEnumerable<Problem> Rules()
        {
            for (var i = 0; i < Shelves.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(Shelves[i].Number))
                {
                    var at = i;
                    yield return Problem.At(() => Shelves[at].Number, "A shelf needs its number.");
                }
            }
        }
    }

    /// <summary>One shelf.</summary>
    public sealed class ShelfRow
    {
        /// <summary>The shelf's number on the printer.</summary>
        public string? Number { get; set; }
    }
}

/// <summary>A form's starting model is drawn as it opens, is no edit of the reader's, and a test states it as <c>given</c>.</summary>
[Collection(FormRowsCollection.Name)]
public sealed class UiFormStartingTests
{
    [Fact]
    public void A_new_records_form_opens_with_its_starting_row_and_nothing_marked_changed()
    {
        var page = Rendered.Visit("/ui-request-form/starting");

        var rows = page.FindAll("input.number").Count;
        var form = page.Find("form");

        Assert.Equal(1, rows);
        Assert.Equal("Leave without saving?", form.Attribute("data-rask-confirm-leave"));
        Assert.Null(form.Attribute("data-rask-edited"));
    }

    [Fact]
    public async Task The_starting_row_is_saved_with_what_the_reader_typed_into_it()
    {
        var page = Rendered.Visit("/ui-request-form/starting");

        await page.On("#number-0").Change("1");
        await page.On("form").Submit();

        Assert.Equal(1, FormStartingPage.Saved);
        Assert.Single(page.FindAll("input.number"));
    }

    [Fact]
    public async Task A_test_states_the_starting_model_as_given_and_the_form_shows_the_rows_rule()
    {
        var shows = Rask.Testing.Test.FormShows<FormStartingPage.YardRequest>(
            m => m.Shelves[0].Number, "", given: static m => m.Shelves = [new()], "A shelf needs its number.");

        await shows;

        Assert.True(shows.IsCompletedSuccessfully);
    }
}
