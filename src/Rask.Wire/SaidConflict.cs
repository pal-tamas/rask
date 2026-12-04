using Rask.Wire;

namespace Rask;

/// <summary>
///     A <see cref="Conflict" /> that crossed a wire or a thread: its own type stayed behind, its sentence and fields came
///     along.
/// </summary>
internal sealed class SaidConflict : Conflict
{
    private readonly string _sentence;

    internal SaidConflict(string sentence, IReadOnlyList<FieldFailure>? failures = null)
        : base(failures) =>
        _sentence = sentence;

    public override string Sentence => _sentence;
}
