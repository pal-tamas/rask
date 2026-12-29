using Rask.Wire;

namespace Rask;

/// <summary>
///     What was sent cannot be taken as it is — HTTP's <c>422 Unprocessable Content</c>: a value object's rule, an
///     aggregate's <c>Saving()</c> over several fields, a unique index, a reference to a row that is not there.
/// </summary>
/// <remarks>
///     <para>
///         Rask's own names the fields (<see cref="Failures" />): a form shows each sentence under its field and stays
///         on the page, a handler outside a form says them in one toast, an endpoint answers a <c>422</c> problem with
///         them. A field's own rule belongs in its value object, so an invalid value cannot exist; derive one only for
///         a business case no value can say.
///     </para>
/// </remarks>
#pragma warning disable CA1710 // named by HTTP, as the web says it (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
#pragma warning disable S3376 // named by its HTTP answer, as an app's own case is (owner decision, write-unions)
public abstract class UnprocessableContent : Exception, IRefusal
#pragma warning restore RCS1194
#pragma warning restore S3376
#pragma warning restore CA1710
{
    private readonly IReadOnlyList<FieldFailure>? _failures;

    /// <summary>Creates the refusal; its <see cref="Sentence" /> says what is wrong.</summary>
    protected UnprocessableContent()
    {
    }

    /// <summary>Creates the refusal with the fields it is about and what caused it.</summary>
    /// <param name="failures">The failures, each under the fields it names; none for the request as a whole.</param>
    /// <param name="innerException">What led to it — a database's refusal of a duplicate, say — for the log only.</param>
    protected UnprocessableContent(IReadOnlyList<FieldFailure>? failures, Exception? innerException = null)
        : base(null, innerException) =>
        _failures = failures;

    /// <summary>What is wrong, written for the person who sent it.</summary>
    public abstract string Sentence { get; }

    /// <inheritdoc />
    public override string Message => Sentence;

    /// <inheritdoc />
    /// <remarks>Never empty: the fields it is about, or one failure about the request as a whole saying <see cref="Sentence" />.</remarks>
    public IReadOnlyList<FieldFailure> Failures => _failures is { Count: > 0 } named ? named : [new FieldFailure(Sentence, [])];

    /// <summary>
    ///     Whether something in it changed since the page showed it, and the page has read it again
    ///     (<see cref="Stale.Reread" />): one row of several may have.
    /// </summary>
    internal virtual bool Reread => false;

    /// <summary>
    ///     The failures grouped by field, each sentence under every field its failure names; the empty key holds what is
    ///     about the request as a whole. The shape that crosses the wire.
    /// </summary>
    public IReadOnlyDictionary<string, string[]> Errors => FieldFailureMap.ToDictionary(Failures);
}
