using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Rask.Pdf.Tests.Host;

/// <summary>
/// A real report, printed: the kit's table over several pages with its heading on each, a footer, and the fonts it names.
/// RASK_PDF_SHOTS=dir writes the portrait and landscape prints there, for a person to look at.
/// </summary>
public sealed partial class SiteDemoPdfTests
{
    private const string Footer = "Szállítási költség — 2026. III. negyedév";

    [Fact]
    public async Task The_report_prints_its_table_over_three_pages_with_the_heading_and_the_footer_on_each()
    {
        TestChromium.Require();
        await using var host = await PrintHost.Start(Fonts());

        var printed = await host.As(PrintHost.Anonymous, () => Pdf.From(PrintTestApp.SiteReport(), new PdfOptions { Footer = Footer }));

        await Keep(printed, host);
        var pages = PrintedPdf.Pages(printed).ToList();
        var table = pages.Where(page => Invoice().IsMatch(page.Text)).ToList();
        Assert.True(table.Count >= 3, $"The report's table runs over {table.Count} pages; it is meant to run over three.");
        Assert.All(table, page => Assert.Contains("Számlaszám", page.Text, StringComparison.Ordinal));
        Assert.All(pages, page => Assert.Contains(Footer, page.Text, StringComparison.Ordinal));
        Assert.NotEmpty(Invoices(pages));
    }

    // Every invoice number, in order: the rows themselves, whatever page a font's metrics put them on.
    private static string[] Invoices(IEnumerable<(double Width, double Height, string Text)> pages) =>
        [.. pages.SelectMany(page => Invoice().Matches(page.Text).Select(match => match.Value))];

    private static async Task Keep(byte[] printed, PrintHost host)
    {
        if (Environment.GetEnvironmentVariable("RASK_PDF_SHOTS") is { Length: > 0 } shots)
        {
            Directory.CreateDirectory(shots);
            await File.WriteAllBytesAsync(Path.Combine(shots, "portrait.pdf"), printed, TestContext.Current.CancellationToken);
            var landscape = await host.As(PrintHost.Anonymous, () => Pdf.From(
                PrintTestApp.SiteReport(), new PdfOptions { Page = PdfPage.A4.Landscape, Footer = Footer }));
            await File.WriteAllBytesAsync(Path.Combine(shots, "landscape.pdf"), landscape, TestContext.Current.CancellationToken);
        }
    }

    internal static Dictionary<string, byte[]> Fonts() => new(StringComparer.Ordinal)
    {
        ["/fonts/inter-latin.woff2"] = File.ReadAllBytes(Path.Combine(Repo(), "src", "Rask.Old", "Fonts", "inter-latin.woff2")),
        ["/fonts/inter-latin-ext.woff2"] = File.ReadAllBytes(Path.Combine(Repo(), "src", "Rask.Old", "Fonts", "inter-latin-ext.woff2")),
    };

    private static string Repo([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    [GeneratedRegex(@"SZ-\d{5}-\w{3}")]
    private static partial Regex Invoice();
}
