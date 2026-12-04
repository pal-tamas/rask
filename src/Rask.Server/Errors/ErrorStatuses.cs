using System.Reflection;
using Microsoft.AspNetCore.Http;
using Rask.Cqrs;
using Rask.Cqrs.Server;
using Rask.Wire;

namespace Rask.Server;

// The status a request that is not a page answers with when it throws: Rask's own exceptions say theirs — not there
// (NotFoundException) 404, a refusal 400, not permitted 403/401 — and anything else is a fault, and answers 500.
internal static class ErrorStatuses
{
    /// <summary>The status <paramref name="thrown" /> answers with.</summary>
    internal static int Of(Exception thrown) => thrown switch
    {
        // What a call wraps an exception in says nothing of its own; the exception inside does.
        TargetInvocationException { InnerException: { } inner } => Of(inner),
        AggregateException { InnerExceptions: [var only] } => Of(only),
        BadRequestException rejected => rejected.Status,
        BadHttpRequestException malformed => malformed.StatusCode,
        ForbiddenException { IsAuthenticated: true } => StatusCodes.Status403Forbidden,
        ForbiddenException => StatusCodes.Status401Unauthorized,
        NotFoundException => StatusCodes.Status404NotFound,
        IFieldFailures { Failures.Count: > 0 } => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status500InternalServerError,
    };
}
