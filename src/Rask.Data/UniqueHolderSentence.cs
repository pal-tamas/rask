namespace Rask.Data;

/// <summary>
///     What a unique value saying <c>UniqueRefused&lt;THolder&gt;</c> is refused with: <paramref name="Say" />, handed the
///     read face — of type <paramref name="Holder" /> — of the stored row that holds the value.
/// </summary>
/// <param name="Holder">The read face the value's <c>Refused</c> takes.</param>
/// <param name="Say">The value's <c>Refused</c>, over a row of <paramref name="Holder" />.</param>
internal sealed record UniqueHolderSentence(Type Holder, Func<object, string> Say);
