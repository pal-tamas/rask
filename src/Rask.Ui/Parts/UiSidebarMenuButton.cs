namespace Rask;

/// <summary>shadcn's <c>SidebarMenuButton</c>: a row's button, and a link once it is given an address.</summary>
/// <remarks>
///     <para>A link to a page of the app is lit while that page is on screen. Give the words a <c>Span</c>, so a long one is cut and not wrapped.</para>
///     <para><b>SidebarMenuButton</b></para>
///     <para>With an address it is a link, lit while its page is shown.</para>
/// </remarks>
public sealed partial class UiSidebarMenuButton : UiSidebarRow
{
    private string? _bubble;

    /// <summary>How it is drawn; plain when unset.</summary>
    public Ui.SidebarMenuButtonVariant? Variant { get; set; }

    /// <summary>How tall it is.</summary>
    public Ui.SidebarMenuButtonSize? Size { get; set; }

    /// <summary>The words beside its icon while the sidebar shows icons alone.</summary>
    public string? Tooltip { get; set; }

    private protected override string PressSlot => "sidebar-menu-button";

    private protected override string Part => "menu-button";

    private protected override string SizeName => Size switch { Ui.SidebarMenuButtonSize.Sm => "sm", Ui.SidebarMenuButtonSize.Lg => "lg", _ => "default" };

    private protected override string? Look => string.Join(' ',
        UiLook.SidebarMenuButton,
        Variant == Ui.SidebarMenuButtonVariant.Outline ? UiLook.SidebarMenuButtonVariantOutline : UiLook.SidebarMenuButtonVariantDefault,
        Size switch
        {
            Ui.SidebarMenuButtonSize.Sm => UiLook.SidebarMenuButtonSizeSm,
            Ui.SidebarMenuButtonSize.Lg => UiLook.SidebarMenuButtonSizeLg,
            _ => UiLook.SidebarMenuButtonSizeDefault,
        });

    private protected override string? PartStyle => Tooltip is null ? null : "anchor-name:--" + BubbleId;

    private string BubbleId => _bubble ??= "ui-tooltip-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture);

    internal override Component?[]? ChildrenArray => null;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        if (Tooltip is not null)
        {
            data["rask-tooltip"] = BubbleId;
        }
    }

    /// <inheritdoc />
    // The bubble stands first: the last <span> is the row's words, which shadcn's class cuts. It repeats those words: they stand in an attribute, which its
    // style draws, so that neither a screen reader nor a search of the page meets them twice.
    protected override IEnumerable<Component?> RenderChildren() => Tooltip is null ? base.RenderChildren() : [Bubble(Tooltip), .. base.RenderChildren()];

    private Component Bubble(string words)
    {
        var place = new PopupScope(BubbleId);
        return Span.Id(BubbleId).Class("ui-popup", UiLook.TooltipContent).Popover(Rask.Core.Popover.Manual).Aria("hidden", "true")
            .Style(place.Hangs(Ui.Side.Right, Ui.Align.Center))
            .Data(("slot", "tooltip-content"), ("words", words), ("open", ""), ("side", "right"), ("align", "center"), ("rask-place", PopupScope.Told(Ui.Side.Right, Ui.Align.Center)))[
            Markup.Span.Class("ui-tooltip-point", UiLook.TooltipArrow).Data("side", "right")
        ];
    }
}
