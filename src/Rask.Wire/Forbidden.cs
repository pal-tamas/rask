using Rask.Wire;

namespace Rask;

/// <summary>
///     Whoever asked may not do it — HTTP's <c>403 Forbidden</c>: an <c>[Authorize]</c> that does not admit them, or a
///     business case of the app's own ("only the driver's own office may close it").
/// </summary>
/// <remarks>
///     Rask's own comes from <c>[Authorize]</c>, and answers <c>401</c> when nobody is signed in. Derive one for a
///     business case and say who may.
/// </remarks>
#pragma warning disable CA1710 // named by HTTP, as the web says it (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
#pragma warning disable S3376 // named by its HTTP answer, as an app's own case is (owner decision, write-unions)
public abstract class Forbidden : Exception, IFieldFailures
#pragma warning restore RCS1194
#pragma warning restore S3376
#pragma warning restore CA1710
{
    private readonly IReadOnlyList<FieldFailure>? _failures;

    /// <summary>Creates the refusal; its <see cref="Sentence" /> says why.</summary>
    protected Forbidden()
    {
    }

    /// <summary>Creates the refusal with the fields it is about and what caused it.</summary>
    /// <param name="failures">The failures, each under the fields it names; none for the request as a whole.</param>
    /// <param name="innerException">What led to it, for the log only.</param>
    protected Forbidden(IReadOnlyList<FieldFailure>? failures, Exception? innerException = null)
        : base(null, innerException) =>
        _failures = failures;

    /// <summary>Why it may not be done, written for the person who asked.</summary>
    public abstract string Sentence { get; }

    /// <inheritdoc />
    public override string Message => Sentence;

    /// <inheritdoc />
    /// <remarks>The fields it is about, or one failure about the request as a whole saying <see cref="Sentence" />.</remarks>
    public IReadOnlyList<FieldFailure> Failures => _failures is { Count: > 0 } named ? named : [new FieldFailure(Sentence, [])];
}
