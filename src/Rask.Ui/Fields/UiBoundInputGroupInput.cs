namespace Rask;

/// <summary>shadcn's <c>InputGroupInput</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiInputGroupInput")]
public sealed partial class UiBoundInputGroupInput<T> : UiBoundTextInput<T>
{
    private protected override HTMLInputElement<T> Shown(HTMLInputElement<T> input) => UiInputGroupInput.Drawn(input, Class);
}
