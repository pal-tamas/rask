using Rask.Wire;

namespace Rask;

/// <summary>
///     What was asked for is not there: <c>await Order.Find(id)</c> for an id no row has, <c>First()</c> over a query
///     that matched nothing.
/// </summary>
/// <remarks>
///     <code>
///     var order = await Order.Find(id);          // NotFoundException when no order has that id
///     var maybe = await Order.FindOrDefault(id); // null instead, when no row is an expected outcome
///     </code>
///     <para>
///         Its message is written for the person who asked, in their language where Rask has the sentence
///         ("No such order: 42."), so it is shown where they are reading, as a <c>RefusedException</c>'s is: a page
///         that throws it while it loads draws the app's not-found page and answers <c>404</c>; a request that is not a
///         page answers a <c>404</c> problem with the message as its <c>detail</c>; a handler's toast and a form's
///         messages say it. A background job that throws it has failed, as with any exception.
///     </para>
///     <para>It is not a fault: it is logged at Information, with no reference to quote.</para>
/// </remarks>
public sealed class NotFoundException : Exception, IFieldFailures
{
    private const string Unspecified = "It is not there.";

    /// <summary>Creates the exception with a generic sentence.</summary>
    public NotFoundException()
        : this(Unspecified)
    {
    }

    /// <summary>Creates the exception with the sentence the person is shown.</summary>
    /// <param name="message">What is not there, written for the person who asked.</param>
    public NotFoundException(string message)
        : base(message ?? Unspecified)
    {
        Failures = [new FieldFailure(message ?? Unspecified, [])];
    }

    /// <summary>Creates the exception with the sentence the person is shown and the exception that caused it.</summary>
    /// <param name="message">What is not there, written for the person who asked.</param>
    /// <param name="innerException">What led to it, for the log only.</param>
    public NotFoundException(string message, Exception innerException)
        : base(message ?? Unspecified, innerException)
    {
        Failures = [new FieldFailure(message ?? Unspecified, [])];
    }

    /// <summary>The name of what was looked for — the aggregate's type name (<c>Order</c>) — when Rask threw it.</summary>
    public string? Subject { get; init; }

    /// <summary>The key that was looked for (<c>Find(id)</c>'s id), or <c>null</c> when a query matched nothing.</summary>
    public object? Key { get; init; }

    /// <inheritdoc />
    /// <remarks>One failure about the request as a whole, carrying the message.</remarks>
    public IReadOnlyList<FieldFailure> Failures { get; }
}
