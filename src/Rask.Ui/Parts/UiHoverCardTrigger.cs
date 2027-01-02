namespace Rask;

/// <summary>shadcn's <c>HoverCardTrigger</c>: the link or button written inside, or its words.</summary>
public sealed partial class UiHoverCardTrigger : UiBlock
{
    /// <summary>How long the pointer rests on it before the card opens, in milliseconds; 600 when unset.</summary>
    public int? Delay { get; set; }

    /// <summary>How long the card stays once the pointer has left, in milliseconds; 300 when unset.</summary>
    public int? CloseDelay { get; set; }

    private Element Trigger(Element opener, string slot) => Opener(opener, slot, null, "anchor-name:--" + PopupScope.Here?.Id, []);
}
