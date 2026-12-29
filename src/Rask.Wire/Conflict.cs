using Rask.Wire;

namespace Rask;

/// <summary>
///     A refusal is how the app says no: the reader is told why in one sentence, and nothing is saved. It is an answer, not a
///     fault, so no page has to catch it.
/// </summary>
/// <remarks>
///     <para>One line refuses, and the method goes on when the condition does not hold.</para>
///     <para><b>Which one</b></para>
///     <list type="table">
///         <listheader><term>Refusal</term><description>When, and what an endpoint answers</description></listheader>
///         <item><term><see cref="Conflict" /></term><description>it cannot be done as things stand: 409</description></item>
///         <item><term><see cref="UnprocessableContent" /></term><description>something entered is wrong, each under its field: 422</description></item>
///         <item><term><see cref="NotFound" /></term><description>it is not there: 404</description></item>
///         <item><term><see cref="Forbidden" /></term><description>this user may not: 403</description></item>
///     </list>
///     <para><b>Where the sentence shows</b></para>
///     <list type="table">
///         <listheader><term>The request came from</term><description>The reader sees it</description></listheader>
///         <item><term>a form</term><description>under the field it names, or above the form</description></item>
///         <item><term>a button</term><description>in a toast</description></item>
///         <item><term>an endpoint</term><description>in the problem's <c>detail</c></description></item>
///         <item><term>a job</term><description>on the dashboard; it is not tried again</description></item>
///     </list>
///     <para>
///         Give a refusal a class of its own when a caller catches it, or when its sentence says a value. Rask's own are
///         <see cref="Stale" />, a save over a newer one, and <see cref="InUse" />, a delete of what something still needs.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Refusing what no reader can do anything about. A state the code should never reach is a bug: throw
///         <c>UnreachableException</c>, so it is logged as one.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Period : Aggregate<PeriodId>
/// {
///     public bool Closed { get; private set; }
///     public DateOnly FirstDay { get; private set; }
///     public DateOnly LastDay { get; private set; }
///
///     public void SetDays(DateOnly firstDay, DateOnly lastDay)
///     {
///         Conflict.When(Closed, "A closed period keeps its days.");
///         UnprocessableContent.When(lastDay < firstDay, () => lastDay, "The last day is before the first.");
///         (FirstDay, LastDay) = (firstDay, lastDay);
///     }
/// }
///     ]]></code>
///     <para>
///         Several things wrong at once are a list of <c>Problem</c>s: <c>UnprocessableContent.When(problems)</c> says each under
///         its field. And a refusal with a class of its own:
///     </para>
///     <code><![CDATA[
/// public sealed class AlreadyClosed(DateOnly on) : Conflict
/// {
///     public override string Sentence => $"This was closed on {on:d}.";
/// }
///     ]]></code>
/// </example>
/// <page address="refusals" title="Refusals" group="Data" order="3" members="Conflict" search="Business errors in C#: refuse with one sentence" />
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
