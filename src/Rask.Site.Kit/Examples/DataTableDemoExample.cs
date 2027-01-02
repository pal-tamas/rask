using System.Globalization;

namespace Rask.Site.Kit;

/// <remarks>
///     <para><b>Pagination</b></para>
///     <para>The table draws its steps under itself, with the size of a page and how many rows are chosen: nothing of it is written.</para>
///     <para><b>Rows of a database</b></para>
///     <para>
///         A long list is read a page at a time: the database sorts and pages, and the address keeps both, so a link leads to what the reader sees. The app's
///         page has the order and the page as query parameters, and each sortable column names its member of an enum.
///     </para>
///     <code><![CDATA[
/// [Route("/payments")]
/// public sealed partial class PaymentsPage : Component
/// {
///     [QueryParam] public PaymentSort Sort { get; set; }
///
///     [QueryParam] public SortDirection Dir { get; set; }
///
///     [QueryParam] public int? Page { get; set; }
///
///     [QueryParam] public int Size { get; set; } = 10;
///
///     private Query<RowPage<Payment>> Rows => Query(() => Read(Sort, Dir, Page ?? 1, Size));
///
///     protected override Component? Render() =>
///         DataTable.Of(Rows).SortIn(Sort, Dir).PageIn(Page, Size).Empty("No payment yet.").NoMatch("No payment matches.")[t => [
///             t.Column(p => p.Email).Sortable(PaymentSort.Email),
///             t.Column(p => p.Amount).Sortable(PaymentSort.Amount)
///         ]];
///
///     // Your app orders its table here, and the database does the work.
///     private static Task<RowPage<Payment>> Read(PaymentSort sort, SortDirection dir, int page, int size) =>
///         Task.FromResult(new RowPage<Payment>(Payments.All, Payments.All.Count, page, size));
/// }
///     ]]></code>
///     <code source="PagedDataTable.cs">https://rask.sh/docs/components/data-table/</code>
///     <code source="DataTableNoRow.cs">https://rask.sh/docs/components/data-table/</code>
/// </remarks>
public sealed partial class DataTableDemoExample : Component
{
    private static readonly CultureInfo Dollars = CultureInfo.GetCultureInfo("en-US");

    private readonly HashSet<string> _chosen = [];

    private string Typed { get; set; } = "";

    protected override Component? Render() =>
        Div.Class("w-full")[
            DataTable.Of(Payments.All.Where(p => p.Email.Contains(Typed, StringComparison.OrdinalIgnoreCase)))
                .Toolbar([Ui.Input.Bind(() => Typed).Live().Placeholder("Filter emails...").Class("max-w-sm"), DataTableViewOptions])[t => [
                t.Select(_chosen, p => p.Id),
                t.Column(p => p.Status).Class("capitalize"),
                t.Column(p => p.Email).Class("lowercase").Sortable(),
                t.Column(p => p.Amount).Cell(p => Div.Class("font-medium")[p.Amount.ToString("C", Dollars)]),
                t.Actions(p => [
                    Ui.DropdownMenuLabel["Actions"],
                    Ui.DropdownMenuItem.OnClick(async () => await Navigator.Clipboard.WriteText(p.Id))["Copy payment ID"],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuItem["View customer"],
                    Ui.DropdownMenuItem["View payment details"]
                ])
            ]]
        ];
}
