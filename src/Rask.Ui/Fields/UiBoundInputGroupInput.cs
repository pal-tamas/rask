namespace Rask;

/// <summary>shadcn's <c>InputGroupInput</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiInputGroupInput")]
public sealed partial class UiBoundInputGroupInput<T> : UiBoundTextInput<T>
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => UiLook.Input + " " + UiLook.InputGroupInput;
}
