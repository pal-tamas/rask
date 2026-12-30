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
    private protected virtual Element Drawn() => TriggerButton.Of(Children);

    /// <inheritdoc />
    protected override Component? Render() => TriggerButton.Asked(Drawn(), TriggerSlot, _asks, _style);
}
