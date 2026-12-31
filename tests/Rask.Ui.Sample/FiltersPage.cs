using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;

namespace Parcels;

/// <summary>A list whose filters stand in a sheet behind a button, two of them pickers over a table.</summary>
[Route("/filters")]
public sealed partial class FiltersPage : Component
{
    private bool _more;

    [QueryParam, Display(Name = "Number")] public string? Number { get; set; }
    [QueryParam] public int? Supplier { get; set; }
    [QueryParam] public int? Warehouse { get; set; }
    [QueryParam] public int? Driver { get; set; }
    [QueryParam] public int? Lane { get; set; }

    protected override Component? Render() =>
        Main.Class("p-8")[
            P.Id("chosen")[$"supplier {Supplier}, warehouse {Warehouse}"],
            Ui.Sheet[
                Ui.SheetTrigger[Ui.Button.Outline["Filters"]],
                Ui.SheetContent[
                    Ui.SheetHeader[Ui.SheetTitle["Filters"]],
                    Ui.FieldGroup.Class("px-4")[
                        Ui.Field.Bind(() => Number),
                        Ui.Field[Ui.FieldLabel["Supplier"], Ui.Combobox.Bind(() => Supplier).Items(new Rows("Supplier"))],
                        Ui.Field[Ui.FieldLabel["Warehouse"], Ui.Combobox.Bind(() => Warehouse).Items(new Rows("Warehouse"))],
                        _more ? Ui.Field[Ui.FieldLabel["Driver"], Ui.Combobox.Bind(() => Driver).Items(new Rows("Driver"))] : null],
                    Ui.Popover[
                        Ui.PopoverTrigger[Ui.Button.Secondary["Lane"]],
                        Ui.PopoverContent[Ui.Field[Ui.FieldLabel["Lane"], Ui.Combobox.Bind(() => Lane).Items(new Rows("Lane"))]]],
                    Ui.SheetFooter[Ui.Button.Secondary.OnClick(() => _more = true)["More"], Ui.SheetClose[Ui.Button["Done"]]]]]
        ];

    /// <summary>What has been read, by the name of the table: the page before the last question of the journey.</summary>
    internal static List<string> Read { get; } = [];

    internal sealed class Rows(string kind) : IChoiceSource<int>
    {
        public object? Question => null;

        public Task<ChoiceRowPage<int>> Page(string typed, int skip, int take, IReadOnlyCollection<int>? picked = null, CancellationToken cancellationToken = default)
        {
            lock (Read)
            {
                Read.Add(kind);
            }

            return Task.FromResult(new ChoiceRowPage<int>([.. Enumerable.Range(skip + 1, take).Select(Row)], 4000, [.. (picked ?? []).Select(Row)]));
        }

        public Task<ChoiceRow<int>?> Find(int id, CancellationToken cancellationToken = default) => Task.FromResult<ChoiceRow<int>?>(Row(id));

        private ChoiceRow<int> Row(int id) => new(id, $"{kind} {id:0000}");
    }
}

/// <summary>What the pickers of <see cref="FiltersPage" /> have read so far.</summary>
[Route("/filters/read")]
public sealed partial class FiltersReadPage : Component
{
    protected override Component? Render()
    {
        lock (FiltersPage.Read)
        {
            return Output[string.Join(' ', FiltersPage.Read)];
        }
    }
}
