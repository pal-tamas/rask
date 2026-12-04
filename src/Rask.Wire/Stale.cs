using Rask.Wire;

namespace Rask;

/// <summary>
///     The record was saved by someone else since it was read — a <see cref="Conflict" />, so HTTP's <c>409</c>:
///     "Közben módosították." and, where the step itself would now refuse, why.
/// </summary>
#pragma warning disable CA1710 // named by HTTP, as the web says it (docs/api-style.md); an Exception suffix would read worse at every throw and catch
public sealed class Stale : Conflict
#pragma warning restore CA1710
{
    private readonly string _sentence;

    internal Stale(string sentence, IReadOnlyList<FieldFailure>? failures = null, Exception? innerException = null)
        : base(failures, innerException) =>
        _sentence = sentence;

    /// <inheritdoc />
    public override string Sentence => _sentence;
}
