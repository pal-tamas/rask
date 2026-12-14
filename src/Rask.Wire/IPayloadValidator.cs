namespace Rask;

/// <summary>
///     Checks an object the app hands across a boundary before it crosses — a job's payload at <c>Jobs.Enqueue</c>, an
///     <c>[OffThread]</c> argument before it leaves the page — by the rules the app already wrote for it: its
///     <c>DataAnnotations</c> attributes and its <c>AbstractValidator&lt;T&gt;</c>.
/// </summary>
/// <remarks>
///     Non-generic because both callers hold the payload as <see cref="object" />: resolving a generic validator from it
///     would mean <c>MakeGenericType</c>, and the browser bundle has no reflection to spare. The Rask host registers the
///     one implementation; where none is registered nothing is checked.
/// </remarks>
internal interface IPayloadValidator
{
    /// <summary>Every failure <paramref name="payload" />'s rules find; none when it is valid.</summary>
    /// <param name="payload">What is about to cross.</param>
    /// <param name="services">The scope a rule resolves its services from — the caller's work in progress.</param>
    /// <returns>The failures, field by field.</returns>
    ValueTask<IReadOnlyList<RequestValidationError>> Validate(object payload, IServiceProvider services);
}
