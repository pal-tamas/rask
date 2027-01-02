<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Pdf

A PDF of a Rask page or component, as the calling user sees it: await Pdf.From(Routes.Report(id)). Rendered on the server like a first GET, [Authorize] first; drawn by a pinned Chrome for Testing headless shell that the build fetches (checksum verified) and the container image carries — never downloaded at run time. Real fonts and every script, table headings repeated on every page, a footer and page numbers. Zero NuGet dependencies: Rask drives the browser over its own DevTools pipe.

A page of the app as a PDF, or a component written for paper: printed on the server, as the person who asks for it would see it.

```csharp
using Rask.Pdf;

[Route("/receipts/{Number}")]
public sealed partial class ReceiptPage : Component
{
    public string Number { get; set; } = "";

    protected override Component? Render() =>
        [H1[$"Receipt {Number}"], Button.Class("print:hidden").OnClick(Print)["Download"]];

    private async Task Print() =>
        Download.File($"receipt-{Number}.pdf", await Pdf.From(Routes.ReceiptPage(Number)), Pdf.ContentType);
}
```

The package is `Rask.Pdf`: `dotnet add package Rask.Pdf`. `From(route)` asks the page's `[Authorize]` first, so nobody prints what they may not open. In a job it prints for the user who enqueued it.

| In `PdfOptions` | It sets |
|---|---|
| `Page = PdfPage.A4.Landscape` | the paper; upright A4 when nothing is said |
| `Margins = PdfMargins.Millimetres(15)` | the margins; 10 mm |
| `Footer = "…"`, `PageNumbers = false` | a line at the foot, and the number of the page, which is on |
| `Tagged = true` | a file a screen reader can follow, which is larger |

On paper a button is left out and a table repeats its heading on every sheet. Leave out a part of your own with the class `print:hidden`.

<!-- demo:pdf-report -->

## The browser that prints

Building the app fetches a pinned Chrome and checks its SHA-256; the running app downloads nothing. The Dockerfile that `rask new` writes copies it into the image with the libraries and fonts it needs, half a gigabyte. On CI keep the [tool cache](https://rask.sh/docs/deployment/#from-github-actions).

For a browser of your own, set `ChromiumPath` and turn the fetch off in the project: `<RaskPdfDownloadChromium>false</RaskPdfDownloadChromium>`. A print whose browser does not start says what is missing, down to the package to install.

## The common mistake

Data that arrives after the first drawing, from a timer or a click. Nobody clicks on paper: read it in `OnMount` or in a query, which the print waits for. A page that is not ready in time is refused and never printed half.

## `Pdf`

| | |
|---|---|
| `Pdf.From(RouteUrl route, PdfOptions? options)` | Prints the app's page at `route`, as the calling user sees it. |
| `Pdf.From(Component component, PdfOptions? options)` | Prints `component` as a whole document of the app — its shell, stylesheet and fonts. |

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Pdf__NoSandbox`.

| `Rask:Pdf` | Default | |
|---|---|---|
| `ChromiumPath` |  | A Chromium or Google Chrome of your own. Unset, the one the build fetched, then the usual places and `PATH`. |
| `NoSandbox` | `false` | Starts Chromium with `--no-sandbox`: for a container whose host refuses the sandbox. The scaffolded Dockerfile sets it. |
| `MaxConcurrentPrints` | `2` | How many documents print at once; the rest wait. A long table may take over a gigabyte of memory while it prints. |
| `MaxPages` | `1000` | The longest document that prints; a longer one fails rather than come out cut short. |
| `Timeout` | `00:00:30` | How long one document may take, from loading its HTML to the last byte of the PDF. |

## Install

```sh
dotnet add package Rask.Pdf
```

The whole guide: https://rask.sh/docs/pdf/
