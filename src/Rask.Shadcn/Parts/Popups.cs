namespace Rask.Shadcn;

/// <summary>What a popup's trigger and its panel share: the panel's id and the name the panel hangs from.</summary>
internal sealed record PopupScope(string Id)
{
    internal static PopupScope? Here => Context.Get<PopupScope>();

    /// <summary>Where the panel hangs: the browser's own anchor positioning. The runtime keeps it inside the viewport from <see cref="Told" />.</summary>
    internal string Hangs(Ui.Side side, Ui.Align align, int gap = 4, int shift = 0)
    {
        var across = side is Ui.Side.Top or Ui.Side.Bottom;
        var away = side switch { Ui.Side.Top => "bottom:calc(anchor(top)", Ui.Side.Right => "left:calc(anchor(right)", Ui.Side.Left => "right:calc(anchor(left)", _ => "top:calc(anchor(bottom)" };
        var along = align switch
        {
            Ui.Align.Start => across ? "left:calc(anchor(left)" : "top:calc(anchor(top)",
            Ui.Align.End => across ? "right:calc(anchor(right)" : "bottom:calc(anchor(bottom)",
            _ => null,
        };
        var beside = along is null ? across ? "justify-self:anchor-center" : "align-self:anchor-center" : string.Create(CultureInfo.InvariantCulture, $"{along} + {shift}px)");
        return string.Create(CultureInfo.InvariantCulture, $"position-anchor:--{Id};inset:auto;margin:0;{away} + {gap}px);{beside};position-try-fallbacks:flip-block,flip-inline");
    }

    internal string Hangs(string align) => Hangs(Ui.Side.Bottom, align switch { "end" => Ui.Align.End, "center" => Ui.Align.Center, _ => Ui.Align.Start });

    /// <summary>The panel where it is written, unseen by the classes of what is around it: a group of buttons rounds its last [data-slot]. shadcn moves it to the end of the page.</summary>
    internal static Component Aside(Component panel) => Markup.Div.Class("contents")[panel];

    /// <summary>The same in the runtime's words.</summary>
    internal static string Told(Ui.Side side, Ui.Align align, int gap = 4, int shift = 0) => string.Create(CultureInfo.InvariantCulture, $"{Name(side)} {Name(align)} {gap} {shift}");

    internal static string Name(Ui.Side side) => side switch { Ui.Side.Top => "top", Ui.Side.Right => "right", Ui.Side.Left => "left", _ => "bottom" };

    internal static string Name(Ui.Align align) => align switch { Ui.Align.Start => "start", Ui.Align.End => "end", _ => "center" };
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
    /// <summary>The side of the trigger it opens on; below when unset.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge of the trigger it lines up with; centred when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps from the trigger; 4 when unset.</summary>
    public int? SideOffset { get; set; }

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
        var (side, align, gap) = (Side ?? Ui.Side.Bottom, Align ?? Ui.Align.Center, SideOffset ?? 4);
        var panel = Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("dialog").Aria("label", AriaLabel).TabIndex(-1)
            .Class("ui-popup", Look.PopoverContent, Class).Style(PopupScope.Here?.Hangs(side, align, gap))
            .Data(Pairs.Of(("slot", "popover-content"), ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, gap)),
                Pairs.When(Shown is not null, "rask-popover-open", Shown == true ? "true" : "false")));

        return PopupScope.Aside((Toggled is { } toggled ? panel.OnToggle(e => toggled(e.NewState == "open")) : panel)[Children ?? []]);
    }

    internal UiPopoverContent Held(bool shown, Func<bool, Task> toggled)
    {
        (Shown, Toggled) = (shown, toggled);
        BuilderRuntime.MarkChanged(this);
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
    /// <summary>The side of the trigger it opens on; below when unset.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge of the trigger it lines up with; the start when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps from the trigger; 4 when unset.</summary>
    public int? SideOffset { get; set; }

    /// <summary>How many pixels it is moved along the trigger.</summary>
    public int? AlignOffset { get; set; }

    /// <summary>Classes for the menu.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (side, align, gap, shift) = (Side ?? Ui.Side.Bottom, Align ?? Ui.Align.Start, SideOffset ?? 4, AlignOffset ?? 0);
        return PopupScope.Aside(Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("menu").TabIndex(-1)
            .Class("ui-popup", Look.DropdownMenuContent, Class).Style(PopupScope.Here?.Hangs(side, align, gap, shift))
            .Data(("slot", "dropdown-menu-content"), ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, gap, shift)),
                ("rask-menu-pointer", ""), ("rask-menu-cursor", ""), ("rask-lock", ""))[Children ?? []]);
    }
}
