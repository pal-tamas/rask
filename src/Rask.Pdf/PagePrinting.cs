using System.Globalization;
using Rask.Core;
using Rask.Core.Printing;
using Rask.Core.Routing;

namespace Rask.Pdf;

/// <summary>
/// A page of the app to PDF: rendered by the host for the caller — never anyone else — then printed with the
/// app's own stylesheet and fonts, and nothing else, reachable. A page that had not settled is never printed.
/// </summary>
internal sealed class PagePrinting(IPrintablePages pages, ChromiumPrinter printer, PrintCaller caller)
{
    public async Task<byte[]> Print(RouteUrl route, PdfOptions? options, CancellationToken cancellation)
    {
        var page = await pages.Render(route, caller.User, caller.Culture, cancellation).ConfigureAwait(false);
        return await Print(page, $"The page at {page.Path}", page.Path, options, cancellation).ConfigureAwait(false);
    }

    public async Task<byte[]> Print(Component component, PdfOptions? options, CancellationToken cancellation)
    {
        var page = await pages.Render(component, caller.User, caller.Culture, cancellation).ConfigureAwait(false);
        var name = component.GetType().Name;
        return await Print(page, $"The component {name}", name, options, cancellation).ConfigureAwait(false);
    }

    private Task<byte[]> Print(PrintablePage page, string subject, string name, PdfOptions? options, CancellationToken cancellation)
    {
        if (page.Unsettled is { } unsettled)
        {
            throw NotSettled(subject, name, unsettled);
        }

        return printer.Print(
            new PrintDocument(page.Html, page.Path, options ?? new PdfOptions(), new Files(pages)) { PageNumbers = caller.PageNumbers }, cancellation);
    }

    // What the page had drawn when its time ran out is not the page — often its first render, the placeholder — so
    // the caller is told which page, how long it had, and what it was still waiting for, rather than handed that.
    private static PageNotSettledException NotSettled(string subject, string name, UnsettledPage unsettled)
    {
        var budget = unsettled.Budget.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
        var why = unsettled.WaveCapReached
            ? $"kept starting new work in every render, so Rask stopped waiting for it before its {budget} (Rask:Server:QuiescenceTimeout) ran out"
            : $"had not settled when its {budget} (Rask:Server:QuiescenceTimeout) ran out";
        var pending = unsettled.Pending.Count > 0 ? string.Join("; ", unsettled.Pending) : "work no component owns";
        var browser = unsettled.BrowserCallQueued
            ? " A JavaScript call was waiting for a browser, and a print has none: load the page's data on the server."
            : string.Empty;
        return new PageNotSettledException(
            $"{subject} {why}, so it is not printed: what it had drawn by then is not the page. Still pending: {pending}.{browser} "
            + "Make that work finish sooner, or give every first render longer with Rask:Server:QuiescenceTimeout.")
        {
            Page = name,
            Budget = unsettled.Budget,
            Pending = unsettled.Pending,
        };
    }

    private sealed class Files(IPrintablePages pages) : IPrintAssets
    {
        public async ValueTask<PrintAsset?> Find(string path, CancellationToken cancellation) =>
            await pages.File(path, cancellation).ConfigureAwait(false) is { } file ? new PrintAsset(file.Body, file.ContentType) : null;
    }
}
