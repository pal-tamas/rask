namespace Rask.Core.Tests.Components;

using static Rask.Core.Tests.Markup;

public partial class OptgroupTests
{
    [Fact]
    public void Unset_props_render_only_the_open_and_close_tags() =>
        Assert.Equal("<optgroup></optgroup>", Optgroup.ToHtml());

    [Fact]
    public void Setting_every_prop_emits_the_expected_attributes()
    {
        Assert.Equal(
            "<optgroup id=\"i\" class=\"c\" style=\"s\" data-k=\"v\" disabled label=\"Group\"></optgroup>",
            Optgroup
                .Disabled(true)
                .Label("Group")
                .Id("i")
                .Class("c")
                .Style("s")
                .Data(new Dictionary<string, string?> { ["k"] = "v" }).ToHtml());
    }

    [Fact]
    public void A_text_child_is_html_encoded() =>
        Assert.Equal("<optgroup>&lt;x&gt;</optgroup>", Optgroup["<x>"].ToHtml());
}
