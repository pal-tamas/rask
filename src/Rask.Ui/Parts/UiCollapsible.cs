namespace Rask;

/// <summary>shadcn's <c>Collapsible</c>: a button that shows and hides a part of the page. The two may stand anywhere inside it.</summary>
/// <remarks>
///     <para><b>Controlled State</b></para>
///     <para>Bound, the member is written as the reader opens and shuts it, and opens or shuts it when the page writes it.</para>
/// </remarks>
public sealed partial class UiCollapsible : UiBlock
{
    private string? _own;
    private bool? _open;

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

    private async Task Turn()
    {
        var open = !IsOpen;
        if (Bind is { } bind)
        {
            ExpressionAccessor.Parse(bind).Setter(open);
        }
        else
        {
            _open = OnOpenChange.HasValue && Open is not null ? null : open;
        }

        await OnOpenChange.Invoke(open);
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var open = IsOpen;
        _own ??= "ui-collapsible-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture);
        return Box("collapsible", null, (open ? "open" : "closed", ""), Pairs.When(Disabled == true, "disabled", ""))[
            Context.Provide(new CollapsibleScope(_own, open, Disabled == true, Turn))[Children ?? []]
        ];
    }
}
