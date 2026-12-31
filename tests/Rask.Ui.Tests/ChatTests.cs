using Rask.Testing;

namespace UiTests;

public sealed partial class ChatTests : ComponentTest
{
    private int _pressed;

    [Fact]
    public async Task A_bubble_a_press_does_something_on_is_a_button_that_submits_nothing()
    {
        var page = Render(() => Ui.Bubble[Ui.BubbleContent.OnClick(() => _pressed++)["Forgot it"]]);

        await page.On("[data-slot=\"bubble-content\"]").Click();

        Assert.Equal(1, _pressed);
        Assert.Equal("button", page.Find("button[data-slot=\"bubble-content\"]").Attribute("type"));
    }

    [Fact]
    public void A_marker_is_a_link_once_it_has_an_address_and_a_box_when_it_has_none()
    {
        var page = Render(static () => Fragment[Ui.Marker.Href("https://rask.sh")[Ui.MarkerContent["There"]], Ui.Marker.Separator[Ui.MarkerContent["Today"]]]);

        Assert.Equal("There", page.Find("a[data-slot=\"marker\"][data-variant=\"default\"]").TextContent);
        Assert.Equal("Today", page.Find("div[data-slot=\"marker\"][data-variant=\"separator\"]").TextContent);
    }

    [Fact]
    public void An_attachment_says_how_far_it_is_and_what_opens_it_is_a_button()
    {
        var page = Render(static () => Ui.Attachment.State(Ui.AttachmentState.Uploading).Vertical[Ui.AttachmentTitle["a.pdf"], Ui.AttachmentTrigger.Aria("label", "Open a.pdf")]);

        var box = page.Find("[data-slot=\"attachment\"]");

        Assert.Equal(("uploading", "vertical", "default"), (box.Attribute("data-state"), box.Attribute("data-orientation"), box.Attribute("data-size")));
        Assert.Equal("button", page.Find("button[data-slot=\"attachment-trigger\"]").Attribute("type"));
    }
}
