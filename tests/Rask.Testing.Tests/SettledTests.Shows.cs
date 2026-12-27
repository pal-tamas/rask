#pragma warning disable RASK014 // test-defined components constructed directly

namespace Rask.Testing.Tests;

using static Rask.Markup;

// Shows / DoesNotShow settle first: the page's pending work is waited for before the text is checked, so a read still
// out cannot change the answer a moment after the check.
public sealed partial class SettledTests
{
    [Fact]
    public void DoesNotShow_cannot_pass_while_a_held_read_would_bring_the_text_in()
    {
        var page = Rendered.Render(new Report(Later(Refunds)));
        page.Patience = TimeSpan.FromSeconds(2);

        var failure = Record.Exception(() => page.DoesNotShow(Refunds));

        var refused = Assert.IsType<PageException>(failure);
        Assert.Contains($"Expected the page not to show \"{Refunds}\"", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Shows_waits_for_a_held_read_before_it_looks()
    {
        var page = Rendered.Render(new Report(Later(Refunds)));

        page.Shows(Refunds);

        Assert.Contains(Refunds, page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_settle_that_runs_out_of_time_falls_through_to_what_the_page_shows()
    {
        var page = Rendered.Render(() => Div[new Stuck()]);
        page.Patience = TimeSpan.FromMilliseconds(100);

        page.Shows("No rows yet");

        page.DoesNotShow("Rows are in");
    }

    [Fact]
    public void A_failed_check_on_a_page_that_never_settled_names_the_work_still_out()
    {
        var page = Rendered.Render(() => Div[new Stuck()]);
        page.Patience = TimeSpan.FromMilliseconds(100);

        var failure = Assert.Throws<PageException>(() => page.Shows("Rows are in"));

        Assert.Contains("Expected the page to show \"Rows are in\"", failure.Message, StringComparison.Ordinal);
        Assert.Contains("did not settle", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Stuck (a Query read)", failure.Message, StringComparison.Ordinal);
    }

    // A read that lands on its own a moment after the page has rendered — after any check that does not wait for it.
    private static async Task<string> Later(string rows)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(20));
        return rows;
    }
}
