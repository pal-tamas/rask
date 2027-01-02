namespace Rask;

/// <summary>shadcn's <c>SidebarInput</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiSidebarInput")]
public sealed partial class UiBoundSidebarInput<T> : UiBoundTextInput<T>
{
    private protected override HTMLInputElement<T> Shown(HTMLInputElement<T> input) => UiSidebarInput.Drawn(input, Class);
}
