namespace Rask;

/// <summary>What a popup's trigger and its panel share: the panel's id and the name the panel hangs from.</summary>
internal sealed record PopupScope(string Id)
{
    /// <summary>Whether it is open, where the page keeps it.</summary>
    internal bool? Open { get; init; }

    /// <summary>Hears the browser open and shut it.</summary>
    internal Func<bool, Task>? Toggled { get; init; }

    /// <summary>A popover nobody has opened yet, as far as the page knows, or one inside another such.</summary>
    internal bool IsShut { get; init; }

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
        var middle = across ? "justify-self:anchor-center" : "align-self:anchor-center";
        var beside = along is null ? middle : string.Create(CultureInfo.InvariantCulture, $"{along} + {shift}px)");
        return string.Create(CultureInfo.InvariantCulture, $"position-anchor:--{Id};inset:auto;margin:0;{away} + {gap}px);{beside};position-try-fallbacks:flip-block,flip-inline");
    }

    internal string Hangs(string align) => Hangs(Ui.Side.Bottom, align switch { "end" => Ui.Align.End, "center" => Ui.Align.Center, _ => Ui.Align.Start });

    /// <summary>The panel where it is written, unseen by the classes of what is around it: a group of buttons rounds its last [data-slot]. shadcn moves it to the end of the page.</summary>
    internal static Component Aside(Component panel) => Markup.Div.Class("ui-no-box")[panel];

    /// <summary>The same in the runtime's words.</summary>
    internal static string Told(Ui.Side side, Ui.Align align, int gap = 4, int shift = 0) => string.Create(CultureInfo.InvariantCulture, $"{Name(side)} {Name(align)} {gap} {shift}");

    internal static string Name(Ui.Side side) => side switch { Ui.Side.Top => "top", Ui.Side.Right => "right", Ui.Side.Left => "left", _ => "bottom" };

    internal static string Name(Ui.Align align) => align switch { Ui.Align.Start => "start", Ui.Align.End => "end", _ => "center" };
}
