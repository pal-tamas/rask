using Rask.Wire;

namespace Rask;

/// <summary>
///     The record was saved by someone else since it was read — a <see cref="Conflict" />, so HTTP's <c>409</c>;
///     the sentence says that it was changed meanwhile and, where the step itself would now refuse, why.
/// </summary>
/// <remarks>
///     <para>
///         When a versioned entry such as <c>Period.Close(id, version)</c> is refused because the version moved on, Rask runs
///         the same step once more on the aggregate as it stands now, and writes nothing. If the step refuses there, the
///         <c>Stale</c> carries that refusal's sentence and fields ("This period is already closed."); if the row is gone it
///         says so; if the step would go through, the plain refusal stands and the reader reviews the change and saves again.
///     </para>
///     <para>
///         So a step must be pure: it changes its own aggregate and calls nothing outside it, no mail, no HTTP, no other
///         aggregate's save. In that run a save throws an <see cref="InvalidOperationException" />, no <c>Db.Lock</c> is taken
///         and no event is published.
///     </para>
///     <para>
///         Code that holds the aggregate (<c>Find</c>, change, <c>Save()</c>) keeps the plain refusal. So does a write staged
///         on a context passed as <c>db:</c>, whose own <c>SaveChangesAsync</c> throws EF Core's
///         <see cref="Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException" />.
///     </para>
/// </remarks>
#pragma warning disable CA1710 // named by HTTP, as the web says it (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
public sealed class Stale : Conflict
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    private readonly string _sentence;

    internal Stale(string sentence, IReadOnlyList<FieldFailure>? failures = null, Exception? innerException = null)
        : base(failures, innerException) =>
        _sentence = sentence;

    /// <inheritdoc />
    public override string Sentence => _sentence;

    /// <summary>
    ///     Whether the version checked was the one the page showed rather than one the caller gave: the page has read the
    ///     aggregate again, and the reader may reload what they loaded by hand.
    /// </summary>
    internal bool Reread { get; init; }
}
