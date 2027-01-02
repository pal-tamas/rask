using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

/// <summary>Where a page carries the script that notes what the page writes before the runtime. What it does in a browser: <c>RuntimeArrivalTests</c>, <c>EarlyThemeTests</c>.</summary>
public sealed class EarlyMarksTests
{
    [Fact]
    public void A_page_has_it_last_in_its_head_and_out_of_the_morphs_reach()
    {
        var page = EarlyMarks.AddTo("<html><head><title>t</title></head><body></body></html>");

        Assert.StartsWith("<html><head><title>t</title><script data-rask-managed>(function(){", page, StringComparison.Ordinal);
        Assert.EndsWith("})();</script></head><body></body></html>", page, StringComparison.Ordinal);
        Assert.Contains("w.__raskWritten={added:a,watch:o,depth:0}", page, StringComparison.Ordinal);
    }

    [Fact]
    public void It_comes_before_the_page_s_own_scripts_and_after_what_says_how_the_page_is_read()
    {
        var page = EarlyMarks.AddTo("<html><head><meta charset=\"utf-8\"><title>t</title><script>theme()</script><script src=\"a.js\"></script></head><body><script>b()</script></body></html>");

        Assert.StartsWith("<html><head><meta charset=\"utf-8\"><title>t</title><script data-rask-managed>(function(){", page, StringComparison.Ordinal);
        Assert.Contains("})();</script><script>theme()</script>", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_part_of_a_page_is_as_it_was() => Assert.Equal("<p>part</p>", EarlyMarks.AddTo("<p>part</p>"));

    [Theory]
    [InlineData("<script data-rask-key=\"tag:script:0\">theme()</script>", true)]
    [InlineData("<script data-rask-appearance=\"\">a()</script><script src=\"/js/theme.js\"></script>", true)]
    [InlineData("<title>t</title>", false)]
    [InlineData("<script data-rask-appearance=\"\">a()</script>", false)] // Rask's own: its dark mode is known to the morph
    [InlineData("<script data-rask-managed>h()</script><script src=\"/rask/rask.js?v=1\"></script><script src=\"/shop/_rask/a/1.js\"></script>", false)]
    [InlineData("<script type=\"application/ld+json\">{}</script>", false)]
    public void A_servers_page_has_it_only_where_the_app_writes_a_script_of_its_own(string head, bool has)
    {
        var page = EarlyMarks.AddWhereAnAppWrites($"<html><head>{head}</head><body><script>later()</script></body></html>");

        Assert.Equal(has, page.Contains("__raskWritten", StringComparison.Ordinal));
    }
}
