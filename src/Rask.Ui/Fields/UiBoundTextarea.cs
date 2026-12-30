namespace Rask;

/// <summary>shadcn's <c>Textarea</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiTextarea")]
public sealed partial class UiBoundTextarea<T> : UiBoundTextBox<T>
{
    private protected override HTMLTextAreaElement<T> Shown(HTMLTextAreaElement<T> area) => UiTextarea.Drawn(area, Class);
}
