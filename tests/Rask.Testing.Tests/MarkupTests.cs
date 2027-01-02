#pragma warning disable RASK014 // test-defined components constructed directly

namespace Rask.Testing.Tests;

using static Rask.Markup;

// HandlerId/Attr reach the first match only, which is useless for a component that wires many elements to
// the same event (a grid's sort headers, a list's row buttons). These pin the all-matches API.
public partial class MarkupTests
{
    private sealed class Trio : Component
    {
        public List<string> Clicked { get; } = [];

        protected override Component? Render() =>
            Div[
                Button.Type(ButtonType.Button).OnClick(() => Clicked.Add("a"))["a"],
                Button.Type(ButtonType.Button).OnClick(() => Clicked.Add("b"))["b"],
                Button.Type(ButtonType.Button).OnClick(() => Clicked.Add("c"))["c"]
            ];
    }

    [Fact]
    public void HandlerIds_lists_every_wired_element()
    {
        var page = Rendered.Render(new Trio());

        Assert.Equal(3, page.HandlerIds("click").Count);
        Assert.Equal(page.HandlerId("click"), page.HandlerIds("click")[0]);
        Assert.Distinct(page.HandlerIds("click"));
    }

    [Fact]
    public async Task HandlerIds_are_in_document_order_so_an_index_hits_that_element()
    {
        // The contract that matters: index N in the list drives the Nth wired element in the markup, not
        // merely *some* element. Without it the list would be unusable for targeting.
        var trio = new Trio();
        var page = Rendered.Render(trio);

        await page.Invoke(page.HandlerIds("click")[1]);

        Assert.Equal(["b"], trio.Clicked);

        await page.Invoke(page.HandlerIds("click")[2]);

        Assert.Equal(["b", "c"], trio.Clicked);
    }

    [Fact]
    public void HandlerIds_is_empty_when_nothing_is_wired()
    {
        var page = Rendered.Render(Div["nothing to click"]);

        Assert.Empty(page.HandlerIds("click"));
    }

    private sealed class TwoLabelled : Component
    {
        protected override Component? Render() =>
            Div[
                Button.Type(ButtonType.Button).Aria(new Dictionary<string, string?> { ["label"] = "Close" })["x"],
                Button.Type(ButtonType.Button).Aria(new Dictionary<string, string?> { ["label"] = "Open" })["o"]
            ];
    }

    [Fact]
    public void Attrs_lists_every_value_and_respects_attribute_boundaries()
    {
        var page = Rendered.Render(new TwoLabelled());

        Assert.Equal(["Close", "Open"], page.Attrs("aria-label"));

        // The bare name must not match inside the longer one — for every match, not just the first.
        Assert.Empty(page.Attrs("label"));
    }

    // Markup works over any HTML string, not just a Page — e.g. markup lifted out of a live
    // payload, which is why it is public rather than folded into Page.
    private const string Payload =
        "<div data-rask-on-click=\"h0\"><span id=\"a\" data-rask-on-click=\"h1\">x</span></div>";

    [Fact]
    public void Markup_reads_attributes_out_of_a_raw_html_string()
    {
        Assert.Equal("h0", AttributeScan.Attr(Payload, "data-rask-on-click"));
        Assert.Equal(["h0", "h1"], AttributeScan.Attrs(Payload, "data-rask-on-click"));
        Assert.Equal("a", AttributeScan.Attr(Payload, "id"));
        Assert.Null(AttributeScan.Attr(Payload, "class"));
        Assert.Empty(AttributeScan.Attrs(Payload, "class"));
    }

    [Fact]
    public void An_unterminated_value_yields_nothing_rather_than_running_on()
    {
        Assert.Null(AttributeScan.Attr("<div id=\"unclosed", "id"));
        Assert.Empty(AttributeScan.Attrs("<div id=\"unclosed", "id"));
    }

    [Fact]
    public void Markup_throws_on_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => AttributeScan.Attr(null!, "id"));
        Assert.Throws<ArgumentNullException>(() => AttributeScan.Attr("<div>", null!));
        Assert.Throws<ArgumentNullException>(() => AttributeScan.Attrs(null!, "id"));
        Assert.Throws<ArgumentNullException>(() => AttributeScan.Attrs("<div>", null!));
    }
}
