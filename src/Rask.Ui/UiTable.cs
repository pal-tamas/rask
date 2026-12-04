using System.Globalization;
using System.Text;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask;

/// <summary>
/// A table of data: Flux's <c>flux:table</c>. Its parts are <see cref="UiTableColumns" /> holding one
/// <see cref="UiTableColumn" /> per heading, and <see cref="UiTableRows" /> holding a
/// <see cref="UiTableRow" /> of <see cref="UiTableCell" />s per record.
/// </summary>
/// <remarks>
/// <para>
/// It renders a column box, a scroll area inside it, and the <c>&lt;table&gt;</c> inside that: a table wider
/// or taller than its box scrolls there instead of pushing the page. Everything an element takes —
/// <c>Id</c>, <c>Class</c>, <c>Data</c>, <c>Aria</c>, the events — lands on the <c>&lt;table&gt;</c>; the
/// box takes <see cref="ContainerClass" />.
/// </para>
/// <para>
/// A cell does not wrap, so a long value widens its column; write <c>whitespace-normal</c> on the cell that
/// should. Columns follow their content until the table has a width: <c>.Class("w-full")</c> and a width on
/// every <see cref="UiTableColumn" /> but one hold them still across pages and sort orders.
/// </para>
/// <para>
/// What every heading and every cell share — Flux's padding, size, ink and dividers — is the kit sheet's, written once on
/// their markers at no weight, so a cell writes only what differs and a class of the call site's on a cell or a heading
/// (<c>ps-10</c>, <c>text-xs</c>) wins as it is. The table itself writes Flux's own class list: a class that contradicts
/// it is written with Tailwind's <c>!</c> (<c>table-auto!</c>), as Flux's guide says.
/// </para>
/// </remarks>
public sealed partial class UiTable : UiElement, IUiHost
{
    /// <summary>
    ///     The direction a sorted column runs backwards, as <see cref="SortIn(string)" /> writes it into the address: a
    ///     page reads its own <c>[QueryParam("dir")] string? Dir</c> with <c>SortDirection.Of(Dir)</c>, which a model
    ///     query orders by — <c>.OrderBy(s =&gt; s.Name, SortDirection.Of(Dir))</c>. Ascending leaves the key out.
    /// </summary>
    public const string Descending = "desc";

    // Flux's table, in Flux's order.
    private const string Base =
        "[:where(&)]:min-w-full table-fixed border-separate border-spacing-0 isolate text-zinc-800 whitespace-nowrap "
        + "[&_dialog]:whitespace-normal [&_[popover]]:whitespace-normal";

    // A bleeding table moves its first and last column in by the distance it bled out — on the table, once, as Flux does.
    private const string BleedEdges =
        "[&_[data-ui-column]:first-child]:ps-[var(--ui-bleed,1.5rem)] "
        + "[&_[data-ui-cell]:first-child]:ps-[var(--ui-bleed,1.5rem)] "
        + "[&_[data-ui-column]:last-child]:pe-[var(--ui-bleed,1.5rem)] "
        + "[&_[data-ui-cell]:last-child]:pe-[var(--ui-bleed,1.5rem)]";

    // The pager under the rows keeps its height when the box is given one to scroll within, as Flux's does.
    private const string Container = "flex flex-col *:data-ui-pagination:shrink-0";

    // The card's bleed contract (UiCard, UiCardBody): --ui-bleed sideways, and — where the table is the first
    // or last thing in the box — --ui-bleed-top / -bottom to that edge, rounded by --ui-bleed-*-radius. A box
    // that states only --ui-bleed, or nothing, bleeds sideways alone.
    private const string Bleeding =
        "-mx-[var(--ui-bleed,1.5rem)] "
        + "first:-mt-[var(--ui-bleed-top,0px)] first:rounded-t-[var(--ui-bleed-top-radius,0px)] "
        + "last:-mb-[var(--ui-bleed-bottom,0px)] last:rounded-b-[var(--ui-bleed-bottom-radius,0px)]";

    // `relative` departs from Flux (owner, 2026-10-14): Flux's frame is static, so an absolutely placed child of a
    // cell — a checkbox's hidden input, a hidden heading — escapes it and the whole page scrolls sideways on a phone.
    private const string ScrollArea = "relative block overflow-auto";

    // A table whose headings name widths (UiTableColumn.Width) fills its box and is never narrower than they take
    // together: the least width is a variable rather than a style of its own, so paper can lift it. Kit defaults, so
    // an app's own `w-auto` wins; `min-w-0!` lifts the least.
    private const string Held = "[:where(&)]:w-full min-w-(--ui-table-least) print:min-w-0";

    // The box of such a table may shrink below it in a grid or a flex row: the table scrolls inside it instead.
    private const string HeldContainer = "min-w-0";

    private static readonly UiPartMarker Marker = new("ui-table");

    // A control the keyboard reaches in the area is scrolled whole into its view, its ring with it (rask-focus.ts).
    private static readonly IReadOnlyDictionary<string, string?> RevealFocus =
        new Dictionary<string, string?>(StringComparer.Ordinal) { ["rask-reveal-focus"] = "" };

    private static readonly IReadOnlyDictionary<string, string?> ScrollEdges =
        new Dictionary<string, string?>(StringComparer.Ordinal) { ["rask-reveal-focus"] = "", ["rask-scroll-edges"] = "" };

    // The least width in rem of this render's columns, or null when no heading names a width.
    private decimal? _least;

    private IQueryState? _query;

    // What the table keeps in the page's address, once SortIn, PageIn or Empty is asked for.
    private UiTableAddress? _address;

    /// <summary>
    ///     Runs the row dividers through the horizontal padding of the box the table sits in, while the first
    ///     and last columns stay in line with that box's content.
    /// </summary>
    /// <remarks>
    ///     The distance is <c>--ui-bleed</c>, 1.5rem unless the box says otherwise: a box of yours states it
    ///     beside its padding — <c>p-4 [--ui-bleed:1rem]</c>. A <see cref="UiCard" /> states it and the rest of
    ///     its bleed variables, so a table that opens or closes a card or its body reaches that edge too.
    /// </remarks>
    public bool? Bleed { get; set; }

    /// <summary>The pager for this table's rows, shown under them and outside the scroll area.</summary>
    public Component? Paginate { get; set; }

    /// <summary>Classes for the box around the table — a height to scroll within, such as <c>max-h-80</c>.</summary>
    public string? ContainerClass { get; set; }

    /// <summary>
    ///     Draws the table from <paramref name="query" />: skeleton rows while it loads, and a row saying there is
    ///     nothing when it found nothing. The headings stay throughout.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Not Flux's: an addition the owner approved (2026-10-21). The first load draws a skeleton row per row
    ///         the pager says the page holds. Every later one — a page, a sort, a filter, a tab — turns the rows on
    ///         screen into skeleton rows at the press, in the browser, at their own heights, and the new rows take
    ///         their place in one step when they are there: nothing under the table moves.
    ///     </para>
    ///     <para>
    ///         The rows are still yours, built from <c>query.Data</c>. A control elsewhere on the page that loads
    ///         other rows names the table: <c>.Aria("controls", "orders")</c> beside <c>Ui.Table.Id("orders")</c>.
    ///     </para>
    /// </remarks>
    /// <param name="query">The query whose result the rows are drawn from.</param>
    /// <typeparam name="TResult">What the query returns.</typeparam>
    /// <returns>This table.</returns>
    public UiTable Of<TResult>(Query<TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        _query = query;
        UiFilterTables.Built(this);
        return this;
    }

    /// <summary>
    ///     As <see cref="Of{TResult}(Query{TResult})" />, waiting for <paramref name="also" /> too: skeleton rows while
    ///     either loads — a query that says which columns to show, say — and the rows, their count and the empty row
    ///     from <paramref name="rows" />.
    /// </summary>
    /// <param name="rows">The query whose result the rows are drawn from.</param>
    /// <param name="also">A query the rows wait for.</param>
    /// <typeparam name="TRows">What the rows' query returns.</typeparam>
    /// <typeparam name="TAlso">What the other query returns.</typeparam>
    /// <returns>This table.</returns>
    public UiTable Of<TRows, TAlso>(Query<TRows> rows, Query<TAlso> also)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(also);
        return Waiting(new UiTableQueries(rows, also));
    }

    /// <summary>As <see cref="Of{TRows, TAlso}(Query{TRows}, Query{TAlso})" />, waiting for two other queries.</summary>
    /// <param name="rows">The query whose result the rows are drawn from.</param>
    /// <param name="also">A query the rows wait for.</param>
    /// <param name="andAlso">Another query the rows wait for.</param>
    /// <typeparam name="TRows">What the rows' query returns.</typeparam>
    /// <typeparam name="TAlso">What the second query returns.</typeparam>
    /// <typeparam name="TAndAlso">What the third query returns.</typeparam>
    /// <returns>This table.</returns>
    public UiTable Of<TRows, TAlso, TAndAlso>(Query<TRows> rows, Query<TAlso> also, Query<TAndAlso> andAlso)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(also);
        ArgumentNullException.ThrowIfNull(andAlso);
        return Waiting(new UiTableQueries(rows, also, andAlso));
    }

    private UiTable Waiting(UiTableQueries queries)
    {
        _query = queries;
        UiFilterTables.Built(this);
        return this;
    }

    /// <summary>
    ///     Draws the table from rows the page loads itself, as <see cref="Of{TResult}" /> draws it from a query:
    ///     skeleton rows while <paramref name="loading" />, and a row saying there is nothing when it holds none.
    /// </summary>
    /// <remarks>
    ///     Not Flux's, as <see cref="Of{TResult}" /> is not: <c>Ui.Table.Loading(_rows is null)[…]</c>. A skeleton row per
    ///     row the pager says the page holds (15 with no pager), a bar per heading.
    /// </remarks>
    /// <param name="loading">Whether the rows are still on their way.</param>
    /// <returns>This table.</returns>
    public UiTable Loading(bool loading)
    {
        var load = _query as UiTableLoad ?? new UiTableLoad();
        load.IsLoading = loading;
        _query = load;
        UiFilterTables.Built(this);
        return this;
    }

    /// <inheritdoc />
    /// <remarks>None: the table renders as its box, with the <c>&lt;table&gt;</c> inside.</remarks>
    protected override string? TagName => null;

    /// <inheritdoc />
    protected override string? ResolveClass() => UiClass.Compose(Base, Bleed is true ? BleedEdges : "", _least is null ? "" : Held, Class);

    private protected override IReadOnlyDictionary<string, string?> ResolveData() => Marker.With(Data);

    /// <inheritdoc />
    protected override Component? Render()
    {
        // Both marks in one step: a second Data step replaces the first, and a bleeding table drawn from a query lost
        // the mark its cells pad against.
        var marks = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (Bleed is true)
        {
            marks["ui-table-bleed"] = "";
        }

        // A list keeping its sort and page in the address renders again whenever the address moves.
        var route = _address is null ? null : UiTableAddress.Route();
        // Every list is remembered as it is left, from the first one shown on: a way back asked for later finds it.
        if (_address is null && UiTableAddress.Route() is { } session)
        {
            _ = UiListAddresses.Of(session);
        }

        if (_address is { } address)
        {
            LiveRenderContext.CurrentSync?.MarkCurrentReadsAmbientState();
            // Where it stands is remembered from here on, so a form's Cancel comes back to it as it was left.
            if (route is not null)
            {
                var addresses = UiListAddresses.Of(route);
                // Its page is named too, so a tab above it that is pressed takes the list back to its first page.
                if (address.PageKey is { } pageKey)
                {
                    addresses.Paged(pageKey);
                }
            }

            address.Sort(Children, route);
            StepBack(route);
        }

        var pager = Paginate ?? _address?.Pager(route);
        if (_query is { } query)
        {
            UiTableSkeleton.Fill(query, Children, pager, _address?.Says(route, Filters, Children));
            marks["rask-skeleton"] = UiTableSkeleton.Word(query);
        }

        _least = UiColumnWidths.Least(Headings(Children));
        var box = Div.Class(Container, Bleed is true ? Bleeding : "", _least is null ? null : HeldContainer, ContainerClass);
        if (marks.Count > 0)
        {
            box = box.Data(marks);
        }

        // A sticky column casts its shadow once rows scroll under it: the runtime marks which sides hide some.
        var area = Div.Class(ScrollArea).Data(Headings(Children).Any(heading => heading.Sticks) ? ScrollEdges : RevealFocus);

        return box[
            area[
                HostedElement.Tag("table").Owner(this)[Children ?? []]
            ],
            pager
        ];
    }

    void IUiHost.WriteHostAttributes(StringBuilder sb)
    {
        if (_least is not { } least)
        {
            WriteAttributes(sb);
            return;
        }

        // The least width rides in the style for the length of the walk, after the call site's own.
        var style = Style;
        Style = string.Concat(style is null ? "" : style.TrimEnd().TrimEnd(';') + "; ", "--ui-table-least: ", least.ToString("0.##", CultureInfo.InvariantCulture), "rem");
        try
        {
            WriteAttributes(sb);
        }
        finally
        {
            Style = style;
        }
    }

    private static IEnumerable<UiTableColumn> Headings(IEnumerable<Component?>? parts) =>
        (parts ?? []).OfType<UiTableColumns>().SelectMany(headings => headings.Children ?? []).OfType<UiTableColumn>();
}
