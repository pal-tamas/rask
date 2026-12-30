namespace Rask;

/// <summary>What opens an overlay: it draws the button written inside, or one around the words written inside.</summary>
public abstract partial class UiOverlayTrigger : Component
{
    private (string, string?)[] _asks = [];
    private string? _style;

    private protected abstract string TriggerSlot { get; }

    internal void Opens(params (string, string?)[] asks) => _asks = asks;

    internal void Anchors(string name) => _style = "anchor-name:--" + name;

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] children = [.. Children ?? []];
        var button = children is [UiButton own] ? own : (UiButton)Ui.Button.Outline[children];
        button = button.Drawn(TriggerSlot, null).Asking(_asks);
        return _style is null ? button : button.Style(_style);
    }
}
