namespace Rask;

/// <summary>shadcn's <c>TraceCollapsibleTrigger</c>: a button around the line written in it, which shows and hides the rest of the step.</summary>
public sealed partial class UiTraceCollapsibleTrigger : UiDisclosureTrigger
{
    // The line is no button: whatever is written in it stands in one, before the arrow.
    private Element Trigger(Element written, string slot, string look, Component arrow) =>
        Trigger((Element)Markup.Button.Type(Rask.Core.ButtonType.Button)[[.. Children ?? [written], arrow]], slot, look);
}
