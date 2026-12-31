namespace Rask;

/// <remarks>
///     <para><b>Rows of a query</b></para>
///     <para>
///         <c>Ui.TableBody.Rows(Rows, Line, empty: "No invoice yet.")</c> draws what a query holds, whichever it is on: ten rows of skeleton while it reads, one row
///         that says so (and offers to read again) when it failed, one row that says there is nothing, or the rows, each as <c>Line</c> draws it. The one-cell rows
///         span the table's columns, which the table counts from its header. The query is a <c>Query&lt;RowPage&lt;T&gt;&gt;</c> or a <c>Query&lt;List&lt;T&gt;&gt;</c>.
///     </para>
///     <para>It draws the whole body: anything written in <c>[…]</c> after it is refused, and a sum belongs in <c>Ui.TableFooter</c>. A <c>Line</c> is a <c>Ui.TableRow</c> with its own <c>Key</c>.</para>
///     <para><b>A list, whole</b></para>
///     <para>
///         The sort headings (<c>Ui.TableHead.SortBy</c>), the rows, the filters in force with their link to clear them (<c>Ui.FilterChips</c>), the page (<c>Ui.Pagination.For</c>)
///         and a row that deletes (<c>Ui.DropdownMenuItem.Delete</c>) are links and steps on the page's own address, which the page reads as <c>[QueryParam]</c> members.
///     </para>
///     <code><![CDATA[
/// public sealed record Invoice(int Id, string Company, int Number);
///
/// [Route("/invoices")]
/// public sealed partial class InvoicesPage : Component
/// {
///     [QueryParam] public string? Company { get; set; }
///
///     [QueryParam] public int? Page { get; set; }
///
///     private Query<RowPage<Invoice>> Rows => Query(() => Read(Company, Page ?? 1));
///
///     protected override Component? Render() => Div.Class("grid gap-4")[
///         Ui.FilterChips[Ui.Badge.Filter(Company)["Company"]],
///         Ui.Table[
///             Ui.TableHeader[Ui.TableRow[
///                 Ui.TableHead.SortBy(nameof(Invoice.Company))["Company"],
///                 Ui.TableHead.SortBy(nameof(Invoice.Number)).Default(SortDirection.Descending)["Number"],
///                 Ui.TableHead[Span.Class("sr-only")["Actions"]]]],
///             Ui.TableBody.Rows(Rows, Line, empty: "No invoice yet.")],
///         Ui.Pagination.For(Rows)];
///
///     private static Component Line(Invoice invoice) => Ui.TableRow.Key(invoice.Id)[
///         Ui.TableCell[invoice.Company],
///         Ui.TableCell[invoice.Number.ToString()],
///         Ui.TableCell[Ui.DropdownMenu[
///             Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Aria("label", "Row menu")[Lucide.Ellipsis]],
///             Ui.DropdownMenuContent[Ui.DropdownMenuItem.Key("delete").Delete(() => { }, invoice.Company)]]]];
///
///     // Your app reads one page here, ordered and filtered by the address.
///     private static Task<RowPage<Invoice>> Read(string? company, int page) =>
///         Task.FromResult(new RowPage<Invoice>([new(1, "Acme Ltd", 120)], 1, page, 15));
/// }
///     ]]></code>
/// </remarks>
public sealed partial class UiTableBody
{
    private BodyRows? _drawn;

    /// <summary>Draws a page of rows: <c>Ui.TableBody.Rows(Invoices, Line, empty: "No invoice yet.")</c>.</summary>
    /// <param name="rows">The query that reads the page.</param>
    /// <param name="line">The row of one item: a <c>Ui.TableRow</c> with its <c>Key</c>.</param>
    /// <param name="empty">What stands in a list that has no row and no filter in force; with a filter in force it is the kit's "nothing matches".</param>
    public UiTableBody Rows<T>(Query<RowPage<T>> rows, Func<T, Component?> line, string? empty = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(line);
        return Drawn(rows.State switch
        {
            Pending => BodyRows.Showing(BodyRows.Cases.Skeleton),
            Failed => BodyRows.Showing(BodyRows.Cases.Failure).Offer(Retry(rows)),
            Loaded<RowPage<T>> loaded => Holding([.. loaded.Data.Rows.Select(line)], empty),
        });
    }

    /// <summary>Draws a list: <c>Ui.TableBody.Rows(Invoices, Line, empty: "No invoice yet.")</c>.</summary>
    /// <param name="rows">The query that reads the list.</param>
    /// <param name="line">The row of one item: a <c>Ui.TableRow</c> with its <c>Key</c>.</param>
    /// <param name="empty">What stands in a list that has no row and no filter in force.</param>
    public UiTableBody Rows<T>(Query<List<T>> rows, Func<T, Component?> line, string? empty = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(line);
        return Drawn(rows.State switch
        {
            Pending => BodyRows.Showing(BodyRows.Cases.Skeleton),
            Failed => BodyRows.Showing(BodyRows.Cases.Failure).Offer(Retry(rows)),
            Loaded<List<T>> loaded => Holding([.. loaded.Data.Select(line)], empty),
        });
    }

    private static BodyRows Holding(Component?[] held, string? empty) =>
        BodyRows.Showing(BodyRows.Cases.Present).Held(held).Empty(empty).Filtered(KitAddress.HoldsFilter(KitAddress.Route));

    private static Component Retry<T>(Query<T> rows) => Ui.Button.Outline.Sm.OnClick(rows.Reload)[RaskStrings.Get(RaskString.TableRetry, "Try again")];

    private UiTableBody Drawn(BodyRows drawn)
    {
        _drawn = drawn;
        return this;
    }

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => _drawn is null ? base.ChildrenArray : null; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren()
    {
        if (_drawn is null)
        {
            return base.RenderChildren();
        }

        if (Children?.Any() == true)
        {
            throw new InvalidOperationException("Ui.TableBody.Rows(…) draws the whole body, so nothing can be written in […] after it: a sum belongs in Ui.TableFooter, and a row's parts in the Line.");
        }

        return [_drawn];
    }
}
