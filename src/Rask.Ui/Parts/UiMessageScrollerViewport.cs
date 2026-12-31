namespace Rask;

/// <summary>shadcn's <c>MessageScrollerViewport</c>: what scrolls.</summary>
public sealed partial class UiMessageScrollerViewport : UiBlock
{
    /// <summary>Whether what is read stays where it is when older messages arrive above it. On when unset.</summary>
    public bool? PreserveScrollOnPrepend { get; set; }

    private HTMLDivElement Viewport(HTMLDivElement box) => box.TabIndex(0).Aria(Pairs.Of(("label", RaskStrings.Get(RaskString.Messages, "Messages"))))
        .Data(Pairs.Of(("rask-messages-view", PreserveScrollOnPrepend == false ? "moves" : ""), Pairs.When(MessageScrollerScope.Here.IsHeld, "pending-scroll", "")));
}
