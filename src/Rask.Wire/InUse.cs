using Rask.Wire;

namespace Rask;

/// <summary>
///     The record cannot go, because something still holds it — a <see cref="Conflict" />, so HTTP's <c>409</c>: a row
///     another one references, or what the aggregate's <c>Deleting()</c> refuse.
/// </summary>
#pragma warning disable CA1710 // named by HTTP, as the web says it (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
public sealed class InUse : Conflict
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    private readonly string _sentence;

    internal InUse(IReadOnlyList<FieldFailure> failures, Exception? innerException = null)
        : base(failures, innerException) =>
        _sentence = RefusalSentences.Said(failures, "It is in use.");

    /// <inheritdoc />
    public override string Sentence => _sentence;
}
