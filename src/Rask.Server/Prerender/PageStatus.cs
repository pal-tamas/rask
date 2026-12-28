using Microsoft.AspNetCore.Http;
using Rask.Core.Live;
using Rask.Core.Messaging;

namespace Rask.Server.Prerender;

/// <summary>The status a rendered page answers with.</summary>
internal static class PageStatus
{
    /// <summary>
    ///     The status a rendered page answers with.
    /// </summary>
    /// <param name="fault">What the root boundary rendered its error document for, or null when it rendered the app.</param>
    /// <param name="declaredStatus">What the page set through <c>IPageResponse.SetStatus</c>, if anything.</param>
    /// <param name="notFoundMounted">
    ///     Whether the render actually mounted the not-found page — at an address no page answers, or in place of a
    ///     page that found nothing of what it was asked for (<c>NotFound</c>) — or the page itself says that the record
    ///     its form edits is not there.
    /// </param>
    /// <param name="forbidden">Whether the route's guard forbids the signed-in user the page, drawn in its layout.</param>
    /// <remarks>
    ///     <para>
    ///         A page that threw does not get to claim it succeeded — the error document is what is being
    ///         served (#607) — a 500, a 404 for what is not there (<c>NotFound</c>), or a refusal's own status
    ///         (<c>Conflict</c> 409, <c>UnprocessableContent</c> 422, <c>Forbidden</c> 403), which is the app saying no to the
    ///         visitor rather than failing. Below that, a page's own status wins, so a page can deliberately answer 200
    ///         where the router would say 404 (a soft 404).
    ///     </para>
    ///     <para>
    ///         The not-found status is gated on the page actually having been MOUNTED, not merely resolved:
    ///         an app that renders its root directly resolves the fallback too, and 404-ing every path such
    ///         an app serves would be a far worse lie than the one being fixed.
    ///     </para>
    /// </remarks>
    internal static int Of(Exception? fault, int? declaredStatus, bool notFoundMounted, bool forbidden)
    {
        if (fault is not null)
        {
            if (RootErrorBoundary.NotFoundOf(fault) is not null)
            {
                return StatusCodes.Status404NotFound;
            }

            // A refusal answers as an endpoint's would: 409 for a Conflict, 422 for UnprocessableContent, 403 for Forbidden.
            return Refusal.Find(fault) is null
                ? StatusCodes.Status500InternalServerError
                : ErrorStatuses.Of(fault);
        }

        if (forbidden)
        {
            return StatusCodes.Status403Forbidden;
        }

        return declaredStatus ?? (notFoundMounted ? StatusCodes.Status404NotFound : StatusCodes.Status200OK);
    }
}
