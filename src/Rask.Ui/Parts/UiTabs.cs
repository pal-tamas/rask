namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Tabs</c>: panels one of which is shown, and the list to choose it from.</para>
///     <para><b>Usage</b></para>
///     <para>
///         Choosing is the browser's: no round trip, and the arrows, Home and End walk the list. <see cref="Bind" /> or <see cref="OnChange" />
///         hears which tab it is; with neither, the page isn't told. With no <see cref="Value" /> the first tab is shown.
///     </para>
///     <para>
///         Around the fields of a form nothing is written for this: a refused save whose first mistake is on a tab that is not shown shows that tab, and the
///         field has the reader's focus.
///     </para>
/// </remarks>
public sealed partial class UiTabs : UiBlock
{
    private string? _own;
    private string? _chosen;
    private string? _told;
    private string? _drawn;
    private int _turn;

    /// <summary>The tab shown, by its <c>Value</c>.</summary>
    public string? Value { get; set; }

    /// <summary>The member that holds the chosen tab's <c>Value</c>.</summary>
    public Expression<Func<string>>? Bind { get; set; }

    /// <summary>With <see cref="Bind" />: tells the page at once, not with the reader's next action. So does <see cref="OnChange" />.</summary>
    public bool? Live { get; set; }

    /// <summary>Runs with the chosen tab's <c>Value</c>.</summary>
    public Callback<string> OnChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private Component Scoped(Component drawn)
    {
        var bound = Bind is { } bind ? ExpressionAccessor.Parse(bind) : null;
        var held = bound is not null ? bound.Getter() as string : Value;
        // What the reader chose holds where nobody else keeps it; a page that hears of it says itself which tab is shown.
        var kept = bound is not null || OnChange.HasValue;
        var said = string.IsNullOrEmpty(held) ? null : held;
        var chosen = kept ? said ?? _chosen : _chosen ?? said;
        var offered = new OfferedOptions("tabs", bound?.PropertyName);
        var scope = new TabsScope(Id ?? (_own ??= "ui-tabs-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)), chosen, offered)
        {
            Vertical = Orientation == Ui.TabsOrientation.Vertical,
            Says = Says(chosen),
            Field = Field(chosen, offered),
        };
        return Context.Provide(scope)[drawn];
    }

    // The turn moves only when the page chose the tab itself: what answers the browser's own choice is an echo, which may come late.
    private string? Says(string? chosen)
    {
        if ((_told ?? _drawn) is { } browser && !string.Equals(browser, chosen, StringComparison.Ordinal))
        {
            _turn++;
        }

        (_told, _drawn) = (null, chosen);
        return chosen is null ? null : string.Create(CultureInfo.InvariantCulture, $"{_turn} {chosen}");
    }

    // Written by the runtime as a tab is chosen. It takes only the name of a tab the reader could press.
    private HTMLInputElement<string>? Field(string? chosen, OfferedOptions offered)
    {
        if (Bind is { } bind)
        {
            var bound = Input.Bind(bind).Type(InputType.Hidden).Data("rask-unguarded", "").AfterBind(Told).TakingOnly(offered);
            return Live == true || OnChange.HasValue ? bound.Live() : bound; // who listens hears it now
        }

        return OnChange.HasValue
            ? Input.Value(chosen ?? "").Type(InputType.Hidden).Data("rask-unguarded", "").OnChange(new Callback<string>(OfferedGuard.One(Told, offered)))
            : null;
    }

    private async Task Told(string name)
    {
        (_told, _chosen) = (name, name);
        await OnChange.Invoke(name);
    }
}
