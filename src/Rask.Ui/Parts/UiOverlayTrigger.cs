namespace Rask;

/// <summary>What opens an overlay: it draws the button written inside, or one around the words written inside.</summary>
public abstract partial class UiOverlayTrigger : Component
{
    private (string, string?)[] _asks = [];
    private string? _style;

    private protected abstract string TriggerSlot { get; }

    internal void Opens(params (string, string?)[] asks) => _asks = asks;

    internal void Anchors(string name) => _style = "anchor-name:--" + name;

    /// <summary>The element that opens it.</summary>
    private protected virtual Element Drawn((string Name, string? Value)[] asks, string? style) => TriggerButton.Asked(TriggerButton.Of(Children), TriggerSlot, asks, style);

    /// <inheritdoc />
    protected override Component? Render() => Drawn(_asks, _style);
}
