namespace Rask;

/// <summary>What opens it: the button written inside, or a plain one around its words.</summary>
public abstract partial class UiOverlayTrigger : UiBlock
{
    private (string, string?)[] _asks = [];
    private string? _style;

    internal void Opens(params (string, string?)[] asks) => _asks = asks;

    internal void Anchors(string name) => _style = "anchor-name:--" + name;

    private protected virtual Element Trigger(Element opener, string slot, string? look = null) => Opener(opener, slot, look, _style, _asks);
}
