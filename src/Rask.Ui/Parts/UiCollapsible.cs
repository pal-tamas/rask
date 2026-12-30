namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Collapsible</c>: a button that shows and hides a part of the page. The two may stand anywhere inside it.</para>
///     <para><b>Usage</b></para>
///     <para>
///         Opening is the browser's, with no round trip. <see cref="Bind" /> or <see cref="OnOpenChange" /> hears whether it is open; with
///         neither, the page isn't told.
///     </para>
///     <para><b>Controlled State</b></para>
///     <para>Bound, the member is written as the reader opens and shuts it, and opens or shuts it when the page writes it.</para>
/// </remarks>
public sealed partial class UiCollapsible : UiBlock
{
    private string? _own;
    private bool? _open;
    private bool? _told;
    private bool? _drawn;
    private int _turn;

    /// <summary>Whether it is open at first, or, where <see cref="OnOpenChange" /> is heard, now.</summary>
    public bool? Open { get; set; }

    /// <summary>The member that says whether it is open.</summary>
    public Expression<Func<bool>>? Bind { get; set; }

    /// <summary>Runs with whether it is open, once that changed.</summary>
    public Callback<bool> OnOpenChange { get; set; }

    /// <summary>Whether it can't be opened or closed.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private bool IsOpen => Bind is { } bind ? (bool)ExpressionAccessor.Parse(bind).Getter()! : _open ?? Open == true;

    // Written by the runtime as the reader opens or closes it: which of the two, and not that it was pressed.
    private async Task Told(string state)
    {
        var open = string.Equals(state, "open", StringComparison.Ordinal);
        _told = open;
        if (Bind is { } bind)
        {
            ExpressionAccessor.Parse(bind).Setter(open);
        }
        else
        {
            // A page that hears of it and says itself whether it is open is the one that knows.
            var isThePages = OnOpenChange.HasValue && Open is not null;
            _open = isThePages ? null : open;
        }

        await OnOpenChange.Invoke(open);
    }

    // The turn moves only when the page itself opened or closed it: what answers the reader's own press is an echo, which may come late.
    private string Says(bool open)
    {
        if ((_told ?? _drawn) is { } browser && browser != open)
        {
            _turn++;
        }

        (_told, _drawn) = (null, open);
        return string.Create(CultureInfo.InvariantCulture, $"{_turn} {Word(open)}");
    }

    private static string Word(bool open) => open ? "open" : "closed";

    private HTMLDivElement Root(HTMLDivElement box) =>
        box.Data(Pairs.Of((Word(IsOpen), ""), ("rask-disclosure", Says(IsOpen)), Pairs.When(Disabled == true, "disabled", "")));

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => Bind is null && !OnOpenChange.HasValue
        ? children
        : [Input.Value(Word(IsOpen)).Type(InputType.Hidden).Data("rask-unguarded", "").Disabled(Disabled == true).OnChange(new Callback<string>(Told)), .. children];

    private Component Scoped(Component drawn) =>
        Context.Provide(new CollapsibleScope(_own ??= "ui-collapsible-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture), IsOpen, Disabled == true))[drawn];
}
