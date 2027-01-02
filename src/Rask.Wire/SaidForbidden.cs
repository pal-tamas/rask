using Rask.Wire;

namespace Rask;

/// <summary>
///     A <see cref="Forbidden" /> of the app's own that crossed a wire or a thread: its own type stayed behind, its
///     sentence came along.
/// </summary>
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
internal sealed class SaidForbidden : Forbidden
#pragma warning restore RCS1194
{
    private readonly string _sentence;

    internal SaidForbidden(string sentence, IReadOnlyList<FieldFailure>? failures = null)
        : base(failures) =>
        _sentence = sentence;

    public override string Sentence => _sentence;
}
