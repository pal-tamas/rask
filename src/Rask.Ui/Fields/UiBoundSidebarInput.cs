namespace Rask;

/// <summary>shadcn's <c>SidebarInput</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiSidebarInput")]
public sealed partial class UiBoundSidebarInput<T> : UiBoundTextInput<T>
{
    private protected override string Slot => "sidebar-input";

    private protected override string Drawn => UiLook.Input + " " + UiLook.SidebarInput;
}
