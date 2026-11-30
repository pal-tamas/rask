namespace Rask.Core.Tests.Components;

using static Rask.Core.Tests.Markup;

public partial class DocumentTests
{
    [Fact]
    public void A_document_with_nothing_set_renders_bare_html_tags() => Assert.Equal("<html></html>", Html.ToHtml());

    [Fact]
    public void A_documents_attributes_render_in_the_order_the_serializer_fixes()
    {
        Assert.Equal(
            // lang/dir are the GLOBAL attributes inherited from Element (#693), so they emit with the plain
            // globals — before data-*. <html> has no attribute of its own left: MDN lists no xmlns, which only
            // an XML parser reads, and Rask serves text/html.
            "<html id=\"i\" class=\"c\" style=\"s\" lang=\"en\" dir=\"ltr\" data-k=\"v\"></html>",
            Html
                .Lang("en")
                .Dir(Dir.Ltr)
                .Id("i")
                .Class("c")
                .Style("s")
                .Data(new Dictionary<string, string?> { ["k"] = "v" }).ToHtml());
    }

    [Fact]
    public void A_documents_text_child_is_html_encoded() =>
        Assert.Equal("<html>&lt;x&gt;</html>", Html["<x>"].ToHtml());
}
