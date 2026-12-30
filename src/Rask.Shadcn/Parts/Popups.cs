namespace Rask.Shadcn;

/// <summary>What a popup's trigger and its panel share: the panel's id and the name the panel hangs from.</summary>
internal sealed record PopupScope(string Id)
{
    internal static PopupScope? Here => Context.Get<PopupScope>();

    // The browser's own anchor positioning; the runtime keeps the panel inside the viewport from data-rask-place.
    internal string Hangs(string align) =>
        $"position-anchor:--{Id};inset:auto;margin:0;top:calc(anchor(bottom) + 4px);{(align == "end" ? "right:anchor(right)" : align == "center" ? "justify-self:anchor-center" : "left:anchor(left)")};position-try-fallbacks:flip-block,flip-inline";
}

/// <summary>What a popover and a menu share: a trigger, and a panel the browser opens beside it.</summary>
public abstract partial class UiPopup : Component
{
    private string? _own;

    private protected abstract string Kind { get; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = new PopupScope(_own ??= "ui-popup-" + UiInstanceCounter.Next().ToString(CultureInfo.InvariantCulture));
        Component?[] children = [.. Children ?? []];
        if (children.OfType<UiOverlayTrigger>().FirstOrDefault() is { } trigger)
        {
            trigger.Opens(("popovertarget", scope.Id), ("aria-haspopup", Kind), ("aria-expanded", "false"));
            trigger.Anchors(scope.Id);
        }

        return Context.Provide(scope)[children];
    }
}

/// <summary>shadcn's <c>Popover</c>.</summary>
public sealed partial class UiPopover : UiPopup { private protected override string Kind => "dialog"; }

/// <summary>shadcn's <c>DropdownMenu</c>: a button and the menu under it.</summary>
public sealed partial class UiDropdownMenu : UiPopup { private protected override string Kind => "menu"; }

/// <summary>shadcn's <c>PopoverContent</c>.</summary>
public sealed partial class UiPopoverContent : Component
{
    /// <summary>Which edge of the trigger it lines up with; centred when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>Classes for the panel.</summary>
    public string? Class { get; set; }

    /// <summary>Its name for assistive tech.</summary>
    public string? AriaLabel { get; set; }

    /// <summary>Set to close it from C#, after a day is picked.</summary>
    internal bool? Shown { get; set; }

    /// <summary>Runs as the browser opens and closes it.</summary>
    internal Func<bool, Task>? Toggled { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var align = Align switch { Ui.Align.Start => "start", Ui.Align.End => "end", _ => "center" };
        var panel = Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("dialog").Aria("label", AriaLabel).TabIndex(-1)
            .Class("ui-popup", Look.PopoverContent, Class).Style(PopupScope.Here?.Hangs(align))
            .Data(("slot", "popover-content"), ("open", ""), ("side", "bottom"), ("rask-place", $"bottom {align} 4 0"));
        if (Shown is { } shown)
        {
            panel = panel.Data("rask-popover-open", shown ? "true" : "false");
        }

        return (Toggled is { } toggled ? panel.OnToggle(e => toggled(e.NewState == "open")) : panel)[Children ?? []];
    }

    internal UiPopoverContent Held(bool shown, Func<bool, Task> toggled)
    {
        (Shown, Toggled) = (shown, toggled);
        Rask.Core.Live.BuilderRuntime.MarkChanged(this);
        return this;
    }
}

public static partial class Ui
{
    /// <summary>Which edge of its trigger a popup lines up with.</summary>
    public enum Align
    {
        /// <summary>The start edges.</summary>
        Start,
        /// <summary>The middles.</summary>
        Center,
        /// <summary>The end edges.</summary>
        End,
    }
}

/// <summary>shadcn's <c>DropdownMenuContent</c>: the menu. The arrows, letters and Escape are the runtime's.</summary>
public sealed partial class UiDropdownMenuContent : Component
{
    /// <summary>Which edge of the trigger it lines up with; the start when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>Classes for the menu.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var align = Align switch { Ui.Align.End => "end", Ui.Align.Center => "center", _ => "start" };
        return Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("menu").TabIndex(-1)
            .Class("ui-popup", Look.DropdownMenuContent, Class).Style(PopupScope.Here?.Hangs(align))
            .Data(("slot", "dropdown-menu-content"), ("open", ""), ("side", "bottom"), ("rask-place", $"bottom {align} 4 0"),
                ("rask-menu-pointer", ""), ("rask-menu-cursor", ""), ("rask-lock", ""))[Children ?? []];
    }
}

/// <summary>shadcn's <c>DropdownMenuItem</c>: a row that runs something, or goes somewhere with <see cref="Href" />.</summary>
public sealed partial class UiDropdownMenuItem : UiPart
{
    /// <summary><c>.Destructive</c> for what can't be undone.</summary>
    public Ui.DropdownMenuItemVariant? Variant { get; set; }

    /// <summary>Where it goes.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Whether it is shown and can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override string? TagName => Href is { Path: not null } ? "a" : "div";

    private protected override string Slot => "dropdown-menu-item";

    private protected override string? PartRole => "menuitem";

    private protected override string? Look => Shadcn.Look.DropdownMenuItem;

    private protected override (string Name, string Value)? Mark => ("variant", Variant == Ui.DropdownMenuItemVariant.Destructive ? "destructive" : "default");

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        TabIndex ??= -1;
        if (Disabled == true)
        {
            data["disabled"] = "";
            aria["disabled"] = "true";
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Href is { Path: not null } href)
        {
            var inApp = href.PageType is not null;
            AppendUrlAttr(sb, "href", inApp ? Rask.Core.Live.LiveOptions.PathBase + href.ToString() : href.ToString());
            if (inApp)
            {
                AppendAttr(sb, "data-rask-nav", null);
            }
        }
    }
}
