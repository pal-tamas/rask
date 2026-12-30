namespace Rask;

/// <summary>shadcn's <c>Input</c> over a member.</summary>
/// <typeparam name="T">The member's type: the text is read as one, and shown as one.</typeparam>
[RaskChainEntry("UiInput")]
public sealed partial class UiBoundInput<T> : UiBoundTextInput<T>;
