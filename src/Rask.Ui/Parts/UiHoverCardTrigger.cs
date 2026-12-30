namespace Rask;

/// <summary>shadcn's <c>HoverCardTrigger</c>: the link or button written inside, or its words.</summary>
public sealed partial class UiHoverCardTrigger : Component
{
    /// <summary>How long the pointer rests on it before the card opens, in milliseconds; 600 when unset.</summary>
    public int? Delay { get; set; }

    /// <summary>How long the card stays once the pointer has left, in milliseconds; 300 when unset.</summary>
    public int? CloseDelay { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] written = [.. Children ?? []];
        var anchor = "anchor-name:--" + PopupScope.Here?.Id;
        return written is [Element own and not UiDrawing]
            ? TriggerButton.Asked(own, "hover-card-trigger", [], anchor)
            : Span.TabIndex(0).Data("slot", "hover-card-trigger").Style(anchor)[written];
    }
}
