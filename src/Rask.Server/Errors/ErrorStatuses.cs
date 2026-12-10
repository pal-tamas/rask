using System.Reflection;
using Microsoft.AspNetCore.Http;
using Rask.Values;
using Rask.Wire;

namespace Rask.Server;

// The status a request that is not a page answers with when it throws: Rask's own exceptions say theirs — not there
// (NotFound) 404, a Conflict 409, an UnprocessableContent 422, not permitted (Forbidden) 403/401, another refusal 400 — and
// anything else is a fault, and answers 500.
internal static class ErrorStatuses
{
    /// <summary>The status <paramref name="thrown" /> answers with.</summary>
    internal static int Of(Exception thrown) => thrown switch
    {
        // What a call wraps an exception in says nothing of its own; the exception inside does.
        TargetInvocationException { InnerException: { } inner } => Of(inner),
        AggregateException { InnerExceptions: [var only] } => Of(only),
        // A body read up to a value object its rules refused (RefusedJsonValueException): refused content, not a malformed request.
        BadHttpRequestException { InnerException: RefusedJsonValueException } or RefusedJsonValueException => StatusCodes.Status422UnprocessableEntity,
        BadHttpRequestException malformed => malformed.StatusCode,
        NotAdmitted { IsAuthenticated: false } => StatusCodes.Status401Unauthorized,
        Forbidden => StatusCodes.Status403Forbidden,
        NotFound => StatusCodes.Status404NotFound,
        Conflict => StatusCodes.Status409Conflict,
        UnprocessableContent => StatusCodes.Status422UnprocessableEntity,
        IFieldFailures { Failures.Count: > 0 } => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status500InternalServerError,
    };
}
