namespace Rask;

/// <summary>shadcn's <c>MessageScrollerButton</c>: goes to the last message, or the first. It is seen only while there is something that way.</summary>
public sealed partial class UiMessageScrollerButton : UiButtonBase
{
    private protected override (string Name, string? Value)[] Asks =>
        [("data-rask-messages-to", Direction is null ? "end" : "start"), ("data-active", "false"), ("inert", null), ("tabindex", "-1")];
}
