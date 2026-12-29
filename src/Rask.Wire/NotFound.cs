using Rask.Wire;

namespace Rask;

/// <summary>
///     What was asked for is not there — HTTP's <c>404 Not Found</c>: <c>await Order.Find(id)</c> for an id no row has,
///     <c>First()</c> over a query that matched nothing, a record deleted since it was read.
/// </summary>
/// <remarks>
///     <code>
///     var order = await Order.Find(id);          // NotFound when no order has that id: a page answers 404
///     var maybe = await Order.FindOrDefault(id); // null instead, where no row is an expected outcome
///     </code>
///     <para>
///         Rask's own says the aggregate's display name ("Nincs ilyen rendelés."). A page that throws it as it loads
///         draws the app's not-found page and answers <c>404</c>; a handler says nothing (what it was about is gone);
///         an endpoint answers a <c>404</c> problem. Derive one for a business case of your own and say what is missing.
///     </para>
/// </remarks>
#pragma warning disable CA1710 // named by HTTP, as the web says it (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
#pragma warning disable S3376 // named by its HTTP answer, as an app's own case is (owner decision, write-unions)
public abstract class NotFound : Exception, IFieldFailures
#pragma warning restore RCS1194
#pragma warning restore S3376
#pragma warning restore CA1710
{
    private readonly IReadOnlyList<FieldFailure>? _failures;

    /// <summary>Creates the refusal; its <see cref="Sentence" /> says what is missing.</summary>
    protected NotFound()
    {
    }

    /// <summary>Creates the refusal with the fields it is about and what caused it.</summary>
    /// <param name="failures">The failures, each under the fields it names; none for the request as a whole.</param>
    /// <param name="innerException">What led to it, for the log only.</param>
    protected NotFound(IReadOnlyList<FieldFailure>? failures, Exception? innerException = null)
        : base(null, innerException) =>
        _failures = failures;

    /// <summary>What is not there, written for the person who asked.</summary>
    public abstract string Sentence { get; }

    /// <inheritdoc />
    public override string Message => Sentence;

    /// <inheritdoc />
    /// <remarks>The fields it is about, or one failure about the request as a whole saying <see cref="Sentence" />.</remarks>
    public IReadOnlyList<FieldFailure> Failures => _failures is { Count: > 0 } named ? named : [new FieldFailure(Sentence, [])];
}
