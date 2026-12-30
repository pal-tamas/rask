namespace Rask;

/// <summary>shadcn's <c>Input</c> over a member.</summary>
/// <remarks>
///     The browser's own input for the member's type: a day is an input of type <c>date</c>, a moment <c>datetime-local</c>, a time <c>time</c>. A <c>decimal</c> is
///     typed in the reader's marks (<c>1 234,50</c> in Hungarian), to the decimals its rule allows.
/// </remarks>
/// <typeparam name="T">The member's type: the text is read as one, and shown as one.</typeparam>
[RaskChainEntry("UiInput")]
public sealed partial class UiBoundInput<T> : UiBoundTextInput<T>
{
    private protected override HTMLInputElement<T> Shown(HTMLInputElement<T> input) => UiInput.Drawn(input, Class);
}
