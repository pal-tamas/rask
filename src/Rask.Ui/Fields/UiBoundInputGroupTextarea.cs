namespace Rask;

/// <summary>shadcn's <c>InputGroupTextarea</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiInputGroupTextarea")]
public sealed partial class UiBoundInputGroupTextarea<T> : UiBoundTextBox<T>
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => UiLook.Textarea + " " + UiLook.InputGroupTextarea;
}
