namespace Rask;

/// <summary>shadcn's <c>MessageScrollerItem</c>: one message.</summary>
public sealed partial class UiMessageScrollerItem : UiBlock
{
    /// <summary>What it is called when it is scrolled to, and when the page is told what is seen.</summary>
    public string? MessageId { get; set; }

    private HTMLDivElement Item(HTMLDivElement box, bool scrollAnchor) =>
        box.Data(Pairs.Of(Pairs.When(MessageId is not null, "message-id", MessageId), ("scroll-anchor", scrollAnchor ? "true" : "false")));
}
