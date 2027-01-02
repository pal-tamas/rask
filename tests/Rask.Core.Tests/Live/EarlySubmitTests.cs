using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

/// <summary>Which pages carry the script that keeps an early submit, and where. What it does in a browser: <c>EarlyFormTests</c>.</summary>
public sealed class EarlySubmitTests
{
    [Fact]
    public void A_page_with_a_form_of_the_apps_has_it_last_in_its_head_and_out_of_the_morphs_reach()
    {
        var page = EarlySubmit.AddTo("<html><head><title>t</title></head><body><form data-rask-on-submit=\"h0\"></form></body></html>");

        Assert.StartsWith("<html><head><title>t</title><script data-rask-managed data-said=\"The page wasn&#39;t ready to take what you sent, so nothing was changed.\">(function(){", page, StringComparison.Ordinal);
        Assert.EndsWith("})();</script></head><body><form data-rask-on-submit=\"h0\"></form></body></html>", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html><head></head><body><form></form></body></html>")]
    [InlineData("<form data-rask-on-submit=\"h0\"></form>")]
    public void A_page_with_none_and_a_part_of_a_page_are_as_they_were(string html) => Assert.Equal(html, EarlySubmit.AddTo(html));
}
