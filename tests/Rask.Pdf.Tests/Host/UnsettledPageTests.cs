using Rask.Pdf.Tests;

namespace Rask.Pdf.Tests.Host;

// A page whose data has not arrived when its time to settle runs out is not the page: printed, it is its first render —
// "Betöltés…" and a footer, as a customer once got for a report. Pdf.From refuses it, and says which page, how long it
// had, and what it was still waiting for. None of these needs a browser: the page is refused before anything prints.
public sealed class UnsettledPageTests
{
    [Fact]
    public async Task A_page_whose_load_is_held_past_its_time_is_refused_naming_the_page_the_time_and_the_load()
    {
        var gate = new PrintGate();
        await using var host = await PrintHost.Start(settle: TimeSpan.FromMilliseconds(200), gate: gate);

        var refused = await Assert.ThrowsAsync<PageNotSettledException>(
            () => host.As(PrintHost.Anonymous, () => Pdf.From(Routes.HeldReportPage())));

        gate.Open();
        Assert.Equal("/print/held", refused.Page);
        Assert.Equal(TimeSpan.FromMilliseconds(200), refused.Budget);
        Assert.Equal(["HeldReportPage (OnMount or OnUpdated)"], refused.Pending);
        Assert.Contains("The page at /print/held had not settled when its 0.2 s (Rask:Server:QuiescenceTimeout) ran out", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Still pending: HeldReportPage (OnMount or OnUpdated).", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_whose_query_read_is_held_past_its_time_is_refused_naming_the_read()
    {
        var gate = new PrintGate();
        await using var host = await PrintHost.Start(settle: TimeSpan.FromMilliseconds(200), gate: gate);

        var refused = await Assert.ThrowsAsync<PageNotSettledException>(
            () => host.As(PrintHost.Anonymous, () => Pdf.From(Routes.HeldQueryPage())));

        gate.Open();
        Assert.Equal("/print/held-query", refused.Page);
        Assert.Contains("HeldQueryPage (a Query read)", refused.Pending);
    }

    [Fact]
    public async Task With_no_time_to_settle_a_page_with_a_load_still_running_is_refused_rather_than_printed_as_its_placeholder()
    {
        var gate = new PrintGate();
        await using var host = await PrintHost.Start(settle: TimeSpan.Zero, gate: gate);

        var refused = await Assert.ThrowsAsync<PageNotSettledException>(
            () => host.As(PrintHost.Anonymous, () => Pdf.From(Routes.HeldReportPage())));

        gate.Open();
        Assert.Equal(TimeSpan.Zero, refused.Budget);
        Assert.Equal(["HeldReportPage (OnMount or OnUpdated)"], refused.Pending);
    }

    [Fact]
    public async Task The_refusal_is_a_timeout_so_code_that_catches_one_still_does()
    {
        var gate = new PrintGate();
        await using var host = await PrintHost.Start(settle: TimeSpan.FromMilliseconds(200), gate: gate);

        var refused = await Assert.ThrowsAnyAsync<TimeoutException>(
            () => host.As(PrintHost.Anonymous, () => Pdf.From(Routes.HeldReportPage())));

        gate.Open();
        Assert.IsType<PageNotSettledException>(refused);
    }

    [Fact]
    public async Task A_page_whose_load_finishes_within_its_time_prints_its_data()
    {
        TestChromium.Require();
        var gate = new PrintGate();
        await using var host = await PrintHost.Start(settle: TimeSpan.FromMinutes(1), gate: gate);
        gate.OpenWhenReached();

        var pdf = await host.As(PrintHost.Anonymous, () => Pdf.From(Routes.HeldReportPage()));

        var text = Assert.Single(PrintedPdf.Pages(pdf)).Text;
        Assert.Contains("Betöltött sorok", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Betöltés…", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_whose_query_read_finishes_within_its_time_prints_its_data()
    {
        TestChromium.Require();
        var gate = new PrintGate();
        await using var host = await PrintHost.Start(settle: TimeSpan.FromMinutes(1), gate: gate);
        gate.OpenWhenReached();

        var pdf = await host.As(PrintHost.Anonymous, () => Pdf.From(Routes.HeldQueryPage()));

        Assert.Contains("Betöltött sorok", Assert.Single(PrintedPdf.Pages(pdf)).Text, StringComparison.Ordinal);
    }

    // The page is drawn twice, before its rows and with them, and its hook wants a browser a print has not: neither fails it.
    [Fact]
    public async Task A_page_whose_hook_asks_for_a_browser_prints_its_data_all_the_same()
    {
        TestChromium.Require();
        var gate = new PrintGate();
        await using var host = await PrintHost.Start(settle: TimeSpan.FromSeconds(10), gate: gate);
        gate.OpenWhenReached();

        var pdf = await host.As(PrintHost.Anonymous, () => Pdf.From(Routes.PaintedReportPage()));

        Assert.Contains("Betöltött sorok", Assert.Single(PrintedPdf.Pages(pdf)).Text, StringComparison.Ordinal);
    }
}
