namespace Rask;

/// <summary>shadcn's <c>HoverCard</c>: a look at what a link leads to, while the pointer rests on it or the keyboard is on it.</summary>
/// <remarks>A finger opens none: what the card says has to be on the page the link goes to.</remarks>
public sealed partial class UiHoverCard : Component
{
    private string? _own;

    /// <inheritdoc />
    protected override Component? Render()
    {
        _own ??= "ui-hover-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture);
        Component?[] children = [.. Children ?? []];
        var trigger = children.OfType<UiHoverCardTrigger>().FirstOrDefault();
        var waits = string.Create(CultureInfo.InvariantCulture, $"{trigger?.Delay ?? 600} {trigger?.CloseDelay ?? 300}");
        return Span.Class("ui-no-box").Data(("slot", "hover-card"), ("rask-hover", _own), ("rask-hover-delay", waits))[Context.Provide(new PopupScope(_own))[children]];
    }
}
