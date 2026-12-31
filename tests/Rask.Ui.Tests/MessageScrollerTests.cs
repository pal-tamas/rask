using Rask.Testing;

namespace UiTests;

public sealed partial class MessageScrollerTests : ComponentTest
{
    private readonly Ui.MessageScrollerApi _scroller = new();
    private Ui.MessageScrollerVisibility? _seen;

    [Fact]
    public void The_box_says_how_it_scrolls_by_shadcns_names_and_is_unseen_until_it_is_where_it_opens()
    {
        var page = Render(static () => Ui.MessageScrollerProvider.AutoScroll().DefaultScrollPosition(Ui.MessageScrollerPosition.LastAnchor).ScrollMargin(12)[Ui.MessageScroller]);

        var box = page.Find("[data-slot=\"message-scroller\"]");

        Assert.Equal("""{"autoScroll":true,"defaultScrollPosition":"last-anchor","scrollMargin":12}""", box.Attribute("data-rask-messages"));
        Assert.Equal("", box.Attribute("data-pending-scroll"));
    }

    [Fact]
    public void One_that_opens_at_its_start_is_seen_at_once()
    {
        var page = Render(static () => Ui.MessageScrollerProvider.DefaultScrollPosition(Ui.MessageScrollerPosition.Start)[Ui.MessageScroller[Ui.MessageScrollerViewport]]);

        Assert.Empty(page.FindAll("[data-pending-scroll]"));
    }

    [Fact]
    public void The_messages_are_a_log_and_each_says_its_name_and_whether_a_turn_begins_with_it()
    {
        var page = Render(static () => Ui.MessageScrollerContent[Ui.MessageScrollerItem.MessageId("a").ScrollAnchor()["Hi"], Ui.MessageScrollerItem["Hello"]]);

        Assert.Equal("additions", page.Find("[role=\"log\"]").Attribute("aria-relevant"));
        Assert.Equal([("a", "true"), (null, "false")], page.FindAll("[data-slot=\"message-scroller-item\"]").Select(static item => (item.Attribute("data-message-id"), item.Attribute("data-scroll-anchor"))));
        Assert.NotNull(page.Find("[data-message-scroller-spacer]").Attribute("hidden"));
    }

    [Fact]
    public async Task Each_wish_of_the_page_is_a_new_one()
    {
        var page = Render(() => Ui.MessageScrollerProvider.Api(_scroller)[Ui.Button.OnClick(() => _scroller.ScrollToMessage("b", Ui.MessageScrollerAlign.Center, smooth: true))["Go"], Ui.MessageScroller]);

        await page.On("button").Click();
        var first = page.Find("[data-slot=\"message-scroller\"]").Attribute("data-rask-messages-go");
        await page.On("button").Click();
        var second = page.Find("[data-slot=\"message-scroller\"]").Attribute("data-rask-messages-go");

        Assert.Equal("""1 {"to":"message","behavior":"smooth","id":"b","align":"center"}""", first);
        Assert.StartsWith("2 ", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_hears_what_is_seen_and_nothing_of_what_no_browser_says()
    {
        var page = Render(() => Ui.MessageScrollerProvider.OnVisibilityChange(seen => _seen = seen)[Ui.MessageScroller]);

        await page.On("[data-rask-messages-visible]").Change("""["q","q","a"]""");
        var heard = _seen;
        await page.On("[data-rask-messages-visible]").Change("no JSON");

        Assert.Equal(("q", "q a"), (heard?.CurrentAnchorId, string.Join(' ', heard?.VisibleMessageIds ?? [])));
        Assert.Same(heard, _seen);
    }
}
