# Rask.Pdf

**A PDF of a Rask page or component** — `await Pdf.From(Routes.RefundReport(id))` returns the PDF's bytes, drawn
by a headless Chromium beside the app, exactly as the calling user sees the page.

- **The page as its first GET renders it**, on the server, for the caller — the session's user in a handler, the
  request's in an endpoint, the enqueuing user in a job. Its `[Authorize]` runs first: a page they could not open
  is never printed. Its data is waited for (`Rask:Server:QuiescenceTimeout`, 5 s): a page still loading when that
  runs out is refused with a `PageNotSettledException` naming what was pending, never printed as its "Loading…".
- **The app's own stylesheet and fonts**, served to the browser from the app's web root. Nothing else is reachable,
  and no script runs.
- **Every script, every accent** — the real fonts are embedded, so ő and ű come out right, copyable and searchable.
- **Tables that run over pages** repeat their heading on each; a foot line and "1 / 5" page numbers are one option.
- **The browser comes from the build, never from the running app**: building an app that references Rask.Pdf
  fetches the pinned Chrome for Testing headless shell into the user cache (its SHA-256 checked first), and the
  scaffolded Dockerfile puts it in the image. Zero NuGet dependencies — Rask drives the browser over its own
  DevTools pipe.

```csharp
using Rask.Pdf;

var pdf = await Pdf.From(Routes.RefundReport(id), new PdfOptions
{
    Page = PdfPage.A4.Landscape,
    Footer = "Visszatérítés — 2026. III. negyedév",
});
Download.File("visszaterites.pdf", pdf, Pdf.ContentType);   // from a button's handler

app.MapGet("/refunds/{id}.pdf", async (Guid id) =>
    Results.File(await Pdf.From(Routes.RefundReport(id)), Pdf.ContentType));
```

Referencing the package turns it on: a `RaskApp` and a hand-wired `builder.AddRask()` host both
register the printer by themselves (an extra `AddRaskPdf()` is harmless). Settings live under `Rask:Pdf`: `ChromiumPath`, `NoSandbox`,
`MaxConcurrentPrints`, `Timeout`, `MaxPages`. Linux and macOS.

Full guide: [rask.sh/docs/guides/pdf/](https://rask.sh/docs/guides/pdf/). Part of [Rask](https://rask.sh).
