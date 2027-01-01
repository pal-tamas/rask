using System.ComponentModel.DataAnnotations;
using Rask.Values;

namespace Parcels;

public sealed record StepLine(int Id, string Name, int Number);

/// <summary>A list with its sort, filters and page in the address, drawn with the kit's steps.</summary>
[Route("/steps")]
public sealed partial class StepsPage : Component
{
    private string _deleted = "";
    private readonly DayModel _when = new();
    private int _saved;

    [QueryParam] public string? Sort { get; set; }

    [QueryParam] public SortDirection Dir { get; set; }

    [QueryParam] public int? Page { get; set; }

    [QueryParam] public string? Name { get; set; }

    [QueryParam] public int? Minimum { get; set; }

    private Query<RowPage<StepLine>> Rows => Query(() => Read(Name, Minimum, Sort, Dir, Page ?? 1));

    private static Task<RowPage<StepLine>> Read(string? name, int? minimum, string? sort, SortDirection dir, int page)
    {
        var all = Enumerable.Range(1, 23).Select(i => new StepLine(i, $"Row {i}", i * 3))
            .Where(r => (name is null || r.Name.Contains(name, StringComparison.Ordinal)) && (minimum is null || r.Number >= minimum));
        var ordered = (string.Equals(sort, "Number", StringComparison.OrdinalIgnoreCase), dir) switch
        {
            (true, SortDirection.Descending) => all.OrderByDescending(r => r.Number),
            (true, _) => all.OrderBy(r => r.Number),
            (_, SortDirection.Descending) => all.OrderByDescending(r => r.Name),
            _ => all.OrderBy(r => r.Id),
        };
        StepLine[] found = [.. ordered];
        var at = Math.Clamp(page, 1, Math.Max(1, (found.Length + 9) / 10));
        return Task.FromResult(new RowPage<StepLine>([.. found.Skip((at - 1) * 10).Take(10)], found.Length, at, 10));
    }

    protected override Component? Render() => Main.Class("grid gap-4 p-6")[
        Input.Bind(() => Name).Id("name").AriaLabel("Name"),
        Input.Bind(() => Minimum).Id("minimum").AriaLabel("Minimum"),
        Ui.FilterChips[Ui.Badge.Filter(Name)["Name"], Ui.Badge.Filter(Minimum)["Minimum"]],
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[
                Ui.TableHead.SortBy(nameof(StepLine.Name))["Name"],
                Ui.TableHead.SortBy(nameof(StepLine.Number))["Number"],
                Ui.TableHead.Class("w-10")[Span.Class("sr-only")["Actions"]]]],
            Ui.TableBody.Rows(Rows, Line, empty: "No row yet.")],
        Ui.Pagination.For(Rows),
        P.Id("deleted")[$"deleted={_deleted}"],
        Form.Model(_when).OnSubmit(() => _saved++)[
            Ui.Field.Bind(() => _when.Day),
            Ui.Field.Bind(() => _when.Period),
            Ui.Button.Submit.Id("save")["Save"]],
        P.Id("saved")[$"saved={_saved}"],
        ConfirmQuestion];

    private Component Line(StepLine row) => Ui.TableRow.Key(row.Id)[
        Ui.TableCell[row.Name],
        Ui.TableCell[row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)],
        Ui.TableCell[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Aria("label", "Row menu")[Lucide.Ellipsis]],
                Ui.DropdownMenuContent[Ui.DropdownMenuItem.Key("delete").Delete(() => _deleted = row.Name, row.Name)]]]];

    private sealed class DayModel
    {
        [Required]
        public DateOnly? Day { get; set; }

        [Required]
        public DateRange? Period { get; set; }
    }
}
