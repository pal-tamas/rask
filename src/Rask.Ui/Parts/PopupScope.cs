namespace Rask;

/// <summary>What a popup's trigger and its panel share: the panel's id and the name the panel hangs from.</summary>
internal sealed record PopupScope(string Id)
{
    internal static PopupScope? Here => Context.Get<PopupScope>();

    // The browser's own anchor positioning; the runtime keeps the panel inside the viewport from data-rask-place.
    internal string Hangs(string align)
    {
        var edge = align switch { "end" => "right:anchor(right)", "center" => "justify-self:anchor-center", _ => "left:anchor(left)" };
        return $"position-anchor:--{Id};inset:auto;margin:0;top:calc(anchor(bottom) + 4px);{edge};position-try-fallbacks:flip-block,flip-inline";
    }
}
