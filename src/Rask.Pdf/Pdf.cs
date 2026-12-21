using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Printing;
using Rask.Core.Routing;

namespace Rask.Pdf;

/// <summary>
/// A PDF of a page or a component of the app, drawn by the headless Chromium installed beside it:
/// <c>var pdf = await Pdf.From(Routes.RefundReport(id));</c>
/// </summary>
/// <remarks>
/// The page is rendered on the server as its first GET would be — static HTML, no live session — for the user
/// making the call, after its <c>[Authorize]</c> admits them: a page they could not open is never printed.
/// </remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "MA0049:Type name should not match containing namespace", Justification = "The namespace is the package's name and the type its front door (owner, 2026-12-03); a call site imports one and calls the other.")]
public static class Pdf
{
    /// <summary>The media type of a PDF, for a download's <c>Content-Type</c>.</summary>
    public const string ContentType = "application/pdf";

    /// <summary>Prints the app's page at <paramref name="route"/>, as the calling user sees it.</summary>
    /// <exception cref="UnauthorizedAccessException">The page's authorization does not admit the caller.</exception>
    /// <exception cref="PageNotSettledException">
    /// The page was still loading when <c>Rask:Server:QuiescenceTimeout</c> ran out, so it is not printed.
    /// </exception>
    /// <exception cref="TimeoutException">The PDF was not ready within <c>Rask:Pdf:Timeout</c>.</exception>
    public static Task<byte[]> From(RouteUrl route, PdfOptions? options = null) =>
        Run((printing, cancellation) => printing.Print(route, options, cancellation));

    /// <summary>Prints <paramref name="component"/> as a whole document of the app — its shell, stylesheet and fonts.</summary>
    /// <exception cref="PageNotSettledException">
    /// The component was still loading when <c>Rask:Server:QuiescenceTimeout</c> ran out, so it is not printed.
    /// </exception>
    /// <exception cref="TimeoutException">The PDF was not ready within <c>Rask:Pdf:Timeout</c>.</exception>
    public static Task<byte[]> From(Component component, PdfOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(component);
        return Run((printing, cancellation) => printing.Print(component, options, cancellation));
    }

    // The caller is whoever the work in progress belongs to: the session's user in a handler or a render, the
    // job's in a job, the request's in an endpoint. Never a user the caller names.
    private static async Task<byte[]> Run(Func<PagePrinting, CancellationToken, Task<byte[]>> print)
    {
        // A request's own services are ambient too, but its user is the request's principal, not a session's.
        var request = new HttpContextAccessor().HttpContext;
        if (Ambient.Needed is { } services && services != request?.RequestServices)
        {
            var user = services.GetService<IUserProvider>()?.Current;
            return await print(Printing(services, user), Ambient.CancellationToken).ConfigureAwait(false);
        }

        // A minimal-API endpoint has no work in progress of Rask's: the request is it, made ambient for this call.
        if (request is null)
        {
            throw new InvalidOperationException(
                "Pdf.From was called outside any work in progress — a handler, a render, a job, a request — so there is "
                + "no app and no user to print for.");
        }

        using (Ambient.Enter(request.RequestServices))
        {
            return await print(Printing(request.RequestServices, request.User), request.RequestAborted).ConfigureAwait(false);
        }
    }

    private static PagePrinting Printing(IServiceProvider services, ClaimsPrincipal? caller)
    {
        var pages = services.GetService<IPrintablePages>() ?? throw new InvalidOperationException(
            "Pdf.From renders the app's pages on the server, and this app has no Rask server host. Print from a "
            + "Rask.Server app (RaskApp, or builder.AddRask()).");
        var printer = services.GetService<ChromiumPrinter>() ?? throw new InvalidOperationException(
            "Pdf.From is not running in this app: builder.AddRask() registers the printer whenever the app "
            + "references Rask.Pdf; a host that does not call AddRask() calls builder.Services.AddRaskPdf().");
        return new PagePrinting(pages, printer, PrintCaller.Of(caller ?? new ClaimsPrincipal(new ClaimsIdentity())));
    }
}
