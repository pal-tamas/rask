namespace Rask;

/// <summary>
///     The record is archived, so it is read-only — a <see cref="Conflict" />, so HTTP's <c>409</c>: "Archiválva — csak
///     olvasható." Only its <c>Restore</c> brings it back. Every write in an archived tenant says it too.
/// </summary>
#pragma warning disable CA1710 // named by what happened, as Stale is (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence, never from a bare message
public sealed class Archived : Conflict
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    private readonly string _sentence;

    internal Archived(string sentence) => _sentence = sentence;

    /// <inheritdoc />
    public override string Sentence => _sentence;
}
