using Rask.Core.Querying;
using Rask.Site.Kit;

namespace Parcels;

public sealed record Payment(int Id, string Status, string Email, decimal Amount);

public enum PaymentSort
{
    Email,
    Amount,
}

/// <summary>shadcn's data-table-demo: rows at hand, which the table sorts and pages by itself.</summary>
[Route("/payments/few")]
public sealed partial class FewPaymentsPage : Component
{
    private static readonly Payment[] Payments =
        [new(1, "success", "ken99@example.com", 316), new(2, "success", "Abe45@example.com", 242), new(3, "processing", "Monserrat44@example.com", 837), new(4, "success", "Silas22@example.com", 874), new(5, "failed", "carmella@example.com", 721)];

    private readonly HashSet<int> _chosen = [];
    private string Typed { get; set; } = "";

    protected override Component? Render() =>
        Main.Class("p-8")[
            DataTable.Of(Payments.Where(p => p.Email.Contains(Typed, StringComparison.OrdinalIgnoreCase)))
                .Toolbar([Ui.Input.Bind(() => Typed).Live(true).Placeholder("Filter emails...").Class("max-w-sm"), DataTableViewOptions])[t => [
                t.Select(_chosen, p => p.Id),
                t.Column(p => p.Status).Class("capitalize"),
                t.Column(p => p.Email).Class("lowercase").Sortable(),
                t.Column(p => p.Amount).Cell(p => p.Amount.ToString("$0.00", System.Globalization.CultureInfo.InvariantCulture)),
                t.Actions(_ => [Ui.DropdownMenuLabel["Actions"], Ui.DropdownMenuItem["Copy payment ID"], Ui.DropdownMenuSeparator, Ui.DropdownMenuItem["View customer"], Ui.DropdownMenuItem["View payment details"]])
            ]]
        ];
}

/// <summary>A list of a thousand: the order and the page stand in the address, and a page of rows is read at a time.</summary>
[Route("/payments")]
public sealed partial class PaymentsPage : Component
{
    [QueryParam] public PaymentSort Sort { get; set; }

    [QueryParam] public SortDirection Dir { get; set; }

    [QueryParam] public int? Page { get; set; }

    [QueryParam] public int Size { get; set; } = 10;

    private Query<RowPage<Payment>> Rows => Query(() => Ledger.Page(Sort, Dir, Page ?? 1, Size));

    protected override Component? Render() =>
        Main.Class("p-4 md:p-8")[
            DataTable.Of(Rows).SortIn(Sort, Dir).PageIn(Page, Size).Empty("No payment yet.").NoMatch("No payment matches.").Unfold(p => $"{p.Email} paid {p.Amount} on the first try.")[t => [
                t.Column(p => p.Email).Sortable(PaymentSort.Email),
                t.Column(p => p.Status).Class("max-sm:hidden"),
                t.Column(p => p.Amount).Sortable(PaymentSort.Amount),
                t.Actions(p => [Ui.DropdownMenuItem[Lucide.Pencil, "Change " + p.Id]])
            ]]
        ];
}

internal static class Ledger
{
    private static readonly Payment[] All = [.. Enumerable.Range(1, 1000).Select(static i => new Payment(i, i % 7 == 0 ? "failed" : "success", $"p{i:0000}@example.com", i * 37 % 1000))];

    internal static async Task<RowPage<Payment>> Page(PaymentSort sort, SortDirection dir, int page, int size)
    {
        await Task.Delay(50); // a database is not at hand
        var down = dir == SortDirection.Descending;
        var rows = sort == PaymentSort.Amount ? (down ? All.OrderByDescending(p => p.Amount) : All.OrderBy(p => p.Amount)) : down ? All.OrderByDescending(p => p.Id) : All.OrderBy(p => p.Id);
        var at = Math.Clamp(page, 1, (All.Length + size - 1) / size);
        return new RowPage<Payment>([.. rows.Skip((at - 1) * size).Take(size)], All.Length, at, size);
    }
}
