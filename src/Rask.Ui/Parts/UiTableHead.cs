namespace Rask;

/// <remarks>
///     <para><b>Sort by it</b></para>
///     <para>
///         <c>Ui.TableHead.SortBy(nameof(Row.Number))["Number"]</c> is a heading a press orders the list by, and a second press turns round: a link on the
///         page's own address (<c>?sort=Number&amp;dir=descending</c>) that takes the list back to its first page. The heading says what it holds in
///         <c>aria-sort</c>. <c>.Default()</c>, or <c>.Default(SortDirection.Descending)</c>, names the heading the list is ordered by while its address names none.
///     </para>
/// </remarks>
public sealed partial class UiTableHead
{
    private SortDirection? _default;

    /// <summary>The member the list is ordered by when this heading is pressed: the page's own sort member, as its address names it.</summary>
    public string? SortBy { get; set; }

    /// <summary>The heading the list is ordered by while its address names none, forwards.</summary>
    /// <exception cref="InvalidOperationException">The heading has no <c>SortBy</c>, so there is nothing to default.</exception>
    public UiTableHead Default() => Default(SortDirection.Ascending);

    /// <summary>The heading the list is ordered by while its address names none, the way <paramref name="direction" /> says: newest first is <c>.Default(SortDirection.Descending)</c>.</summary>
    /// <exception cref="InvalidOperationException">The heading has no <c>SortBy</c>, so there is nothing to default.</exception>
    public UiTableHead Default(SortDirection direction)
    {
        _default = SortBy is null
            ? throw new InvalidOperationException("Ui.TableHead.Default() says which heading the list is ordered by, and a heading with no SortBy orders nothing: write Ui.TableHead.SortBy(nameof(Row.Name)).Default().")
            : direction;
        return this;
    }

    // Whether this heading is the one the list is ordered by, and which way: what the address says, else what the page started with.
    private (bool Sorted, bool Falls) Reading(RouteState? route)
    {
        var sort = route?.Query["sort"].ToString() ?? "";
        var sorted = sort.Length == 0 ? _default is not null : string.Equals(sort, SortBy, StringComparison.OrdinalIgnoreCase);
        var way = route?.Query["dir"].ToString() ?? "";
        return (sorted, sorted && (way.Length > 0 ? string.Equals(way, "descending", StringComparison.Ordinal) : _default is SortDirection.Descending));
    }

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (SortBy is null)
        {
            return;
        }

        var (sorted, falls) = Reading(KitAddress.Route);
        aria["sort"] = Word(sorted, falls);
    }

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => SortBy is null ? base.ChildrenArray : null; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren()
    {
        if (SortBy is not { } by || KitAddress.Route is not { } route)
        {
            return base.RenderChildren();
        }

        var (sorted, falls) = Reading(route);
        var address = route
            .With("sort", _default is null ? by : null)
            .With("dir", Turned(sorted, falls))
            .With("page", null);
        return [Ui.Button.Ghost.Sm.Class("ui-sort-button").Href(address)[[.. Children ?? [], Arrow(sorted, falls)]]];
    }

    private static string Word(bool sorted, bool falls)
    {
        if (!sorted)
        {
            return "none";
        }

        return falls ? "descending" : "ascending";
    }

    // The direction a press asks for, named by the address unless it is the one the page starts with.
    private string? Turned(bool sorted, bool falls)
    {
        if (!sorted || falls == (_default is not SortDirection.Descending))
        {
            return null;
        }

        return falls ? "ascending" : "descending";
    }

    private static LucideIcon Arrow(bool sorted, bool falls)
    {
        if (!sorted)
        {
            return Lucide.ChevronsUpDown;
        }

        return falls ? Lucide.ArrowDown : Lucide.ArrowUp;
    }

    /// <summary>How many columns it spans.</summary>
    public int? ColSpan { get; set; }

    /// <summary>How many rows it spans.</summary>
    public int? RowSpan { get; set; }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (ColSpan is { } columns)
        {
            AppendAttr(sb, "colspan", columns);
        }

        if (RowSpan is { } rows)
        {
            AppendAttr(sb, "rowspan", rows);
        }
    }
}
