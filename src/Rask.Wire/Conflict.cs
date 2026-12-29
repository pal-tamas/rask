using Rask.Wire;

namespace Rask;

/// <summary>
///     The request cannot be done as things stand — HTTP's <c>409 Conflict</c>: a step's precondition, a record in
///     use, a save over a newer one (<see cref="Stale" />). Derive one per business case and say why.
/// </summary>
/// <remarks>
///     <code>
///     public sealed class AlreadyFiled(Day on) : Conflict
///     {
///         public override string Sentence => $"Már beadva: {on}.";
///     }
///
///     public void Close(Day on)
///     {
///         if (FiledOn is { } filed) throw new AlreadyFiled(filed);
///         ClosedOn = on;
///     }
///     </code>
///     <para>
///         It is a business answer, not a fault: nothing is saved and the transaction rolls back, and Rask says the
///         <see cref="Sentence" /> wherever the request came from — a toast after a handler, the form's own messages,
///         a <c>409</c> problem from an endpoint, <c>Elutasítva</c> on a job — and logs it at Information. Catch it only
///         where the page does something else.
///     </para>
/// </remarks>
#pragma warning disable CA1710 // named by HTTP, as the web says it (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
#pragma warning disable S3376 // named by its HTTP answer, as an app's own case is (owner decision, write-unions)
public abstract class Conflict : Exception, IFieldFailures
#pragma warning restore RCS1194
#pragma warning restore S3376
#pragma warning restore CA1710
{
    private readonly IReadOnlyList<FieldFailure>? _failures;

    /// <summary>Creates the refusal; its <see cref="Sentence" /> says why.</summary>
    protected Conflict()
    {
    }

    /// <summary>Creates the refusal with the fields it is about and what caused it.</summary>
    /// <param name="failures">The failures, each under the fields it names; none for the request as a whole.</param>
    /// <param name="innerException">What led to it, for the log only.</param>
    protected Conflict(IReadOnlyList<FieldFailure>? failures, Exception? innerException = null)
        : base(null, innerException) =>
        _failures = failures;

    /// <summary>Why it cannot be done, written for the person who asked.</summary>
    public abstract string Sentence { get; }

    /// <inheritdoc />
    public override string Message => Sentence;

    /// <inheritdoc />
    /// <remarks>The fields it is about, or one failure about the request as a whole saying <see cref="Sentence" />.</remarks>
    public IReadOnlyList<FieldFailure> Failures => _failures is { Count: > 0 } named ? named : [new FieldFailure(Sentence, [])];
}
