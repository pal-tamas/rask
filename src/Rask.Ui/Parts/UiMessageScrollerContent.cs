namespace Rask;

/// <summary>shadcn's <c>MessageScrollerContent</c>: the messages, a log to a screen reader, which hears each as it comes.</summary>
public sealed partial class UiMessageScrollerContent : UiBlock
{
    private static HTMLDivElement Content(HTMLDivElement box) => box.Aria(Pairs.Of(("relevant", "additions"))).Data(Pairs.Of(("rask-messages-content", "")));

    // Room under a turn that is held at the top, before its answer fills it.
    private static IEnumerable<Component?> Inside(IEnumerable<Component?> children) =>
        [.. children, Div.Key("message-scroller-spacer").Aria("hidden", "true").Data("message-scroller-spacer", "").Hidden(true)];
}
