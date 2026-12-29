using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Printing;
using Rask.Core.Routing;

namespace Rask.Pdf;

/// <summary>
///     A page of the app as a PDF, or a component written for paper: printed on the server, as the person who asks for it would see it.
/// </summary>
/// <remarks>
///     <para>
///         The package is <c>Rask.Pdf</c>: <c>dotnet add package Rask.Pdf</c>. <c>From(route)</c> asks the page's <c>[Authorize]</c>
///         first, so nobody prints what they may not open. In a job it prints for the user who enqueued it.
///     </para>
///     <list type="table">
///         <listheader><term>In <c>PdfOptions</c></term><description>It sets</description></listheader>
///         <item><term><c>Page = PdfPage.A4.Landscape</c></term><description>the paper; upright A4 when nothing is said</description></item>
///         <item><term><c>Margins = PdfMargins.Millimetres(15)</c></term><description>the margins; 10 mm</description></item>
///         <item><term><c>Footer = "…"</c>, <c>PageNumbers = false</c></term><description>a line at the foot, and the number of the page, which is on</description></item>
///         <item><term><c>Tagged = true</c></term><description>a file a screen reader can follow, which is larger</description></item>
///     </list>
///     <para>
///         On paper a button is left out and a table repeats its heading on every sheet. Leave out a part of your own with the class
///         <c>print:hidden</c>.
///     </para>
///     <code source="PdfReport.cs">What a button prints, drawn on the page: https://rask.sh/docs/guides/pdf/</code>
///     <para><b>The browser that prints</b></para>
///     <para>
///         Building the app fetches a pinned Chrome and checks its SHA-256; the running app downloads nothing. The Dockerfile that
///         <c>rask new</c> writes copies it into the image with the libraries and fonts it needs, half a gigabyte. On CI keep the <see href="https://rask.sh/docs/guides/deployment/#caching-the-builds-tools-in-ci">tool cache</see>.
///     </para>
///     <para>
///         For a browser of your own, set <c>ChromiumPath</c> and turn the fetch off in the project:
///         <c>&lt;RaskPdfDownloadChromium&gt;false&lt;/RaskPdfDownloadChromium&gt;</c>. A print whose browser does not start says what
///         is missing, down to the package to install.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Data that arrives after the first drawing, from a timer or a click. Nobody clicks on paper: read it in <c>OnMount</c> or in a
///         query, which the print waits for. A page that is not ready in time is refused and never printed half.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Pdf;
///
/// [Route("/receipts/{Number}")]
/// public sealed partial class ReceiptPage : Component
/// {
///     public string Number { get; set; } = "";
///
///     protected override Component? Render() =>
///         [H1[$"Receipt {Number}"], Button.Class("print:hidden").OnClick(Print)["Download"]];
///
///     private async Task Print() =>
///         Download.File($"receipt-{Number}.pdf", await Pdf.From(Routes.ReceiptPage(Number)), Pdf.ContentType);
/// }
///     ]]></code>
/// </example>
/// <page address="pdf" title="PDF" group="Backend services" order="9" steps="none" members="Pdf" search="HTML to PDF in .NET: print a page or a component" />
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
