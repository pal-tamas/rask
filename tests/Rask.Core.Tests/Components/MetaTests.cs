namespace Rask.Core.Tests.Components;

using static Rask.Core.Tests.Markup;

public partial class MetaTests
{
    [Fact]
    public void Unset_props_render_a_self_closing_tag() => Assert.Equal("<meta />", Meta.ToHtml());

    [Fact]
    public void Setting_every_prop_emits_the_expected_attributes()
    {
        Assert.Equal(
            "<meta id=\"i\" class=\"c\" style=\"s\" data-k=\"v\" name=\"viewport\" http-equiv=\"x-ua-compatible\" content=\"width=device-width\" charset=\"utf-8\" />",
            Meta
                .Charset("utf-8")
                .Name("viewport")
                .Content("width=device-width")
                .HttpEquiv(MetaHttpEquiv.XUaCompatible)
                .Id("i")
                .Class("c")
                .Style("s")
                .Data(new Dictionary<string, string?> { ["k"] = "v" }).ToHtml());
    }
}
