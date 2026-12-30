namespace Rask;

/// <summary>shadcn's <c>InputGroupTextarea</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiInputGroupTextarea")]
public sealed partial class UiBoundInputGroupTextarea<T> : UiBoundTextBox<T>
{
    private protected override HTMLTextAreaElement<T> Shown(HTMLTextAreaElement<T> area) => UiInputGroupTextarea.Drawn(area, Class);
}
