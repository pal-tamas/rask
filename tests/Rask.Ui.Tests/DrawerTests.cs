using Rask.Testing;

namespace UiTests;

public sealed partial class DrawerTests : ComponentTest
{
    private readonly List<string> _heard = [];

    [Fact]
    public void It_is_a_dialog_named_by_its_title_that_a_swipe_down_puts_away()
    {
        var page = Render(() => Ui.Drawer.ShowSwipeHandle()[Ui.DrawerTrigger["Open"], Ui.DrawerContent[Ui.DrawerTitle["Pick a time"]]]);

        var root = page.Find("dialog");

        Assert.Equal("down", root.Attribute("data-rask-drawer"));
        Assert.Equal(page.Find("[data-slot=\"drawer-title\"]").Attribute("id"), root.Attribute("aria-labelledby"));
        Assert.Equal(root.Attribute("id"), page.Find("[data-slot=\"drawer-trigger\"]").Attribute("commandfor"));
        Assert.Equal("y", page.Find("[data-slot=\"drawer-popup\"]").Attribute("data-swipe-axis"));
        Assert.Single(page.FindAll("[data-slot=\"drawer-swipe-handle\"]"));
        Assert.Single(page.FindAll("[data-slot=\"drawer-overlay\"]"));
    }

    [Fact]
    public void One_inside_another_dims_the_page_no_further()
    {
        var page = Render(() => Ui.Drawer[Ui.DrawerContent[Ui.Drawer.SwipeDirection(Ui.SwipeDirection.Right)[Ui.DrawerTrigger["More"], Ui.DrawerContent["In front"]]]]);

        var popups = page.FindAll("[data-slot=\"drawer-popup\"]");

        Assert.Equal(["down", "right"], popups.Select(static p => p.Attribute("data-swipe-direction")));
        Assert.Equal(["y", "x"], popups.Select(static p => p.Attribute("data-swipe-axis")));
        Assert.Single(page.FindAll("[data-slot=\"drawer-overlay\"]"));
    }

    [Theory]
    [InlineData(false, "auto")]
    [InlineData(true, "manual")]
    public void With_the_page_in_use_it_is_a_popover_over_nothing_dimmed(bool stays, string kind)
    {
        var page = Render(() => Ui.Drawer.Modal(false).DisablePointerDismissal(stays)[Ui.DrawerTrigger["Open"], Ui.DrawerContent[Ui.DrawerClose["Close"]]]);

        var root = page.Find("[data-rask-drawer]");

        Assert.Equal(kind, root.Attribute("popover"));
        Assert.Equal("dialog", root.Attribute("role"));
        Assert.Equal(root.Attribute("id"), page.Find("[data-slot=\"drawer-trigger\"]").Attribute("popovertarget"));
        Assert.Equal("hide", page.Find("[data-slot=\"drawer-close\"]").Attribute("popovertargetaction"));
        Assert.Empty(page.FindAll("[data-slot=\"drawer-overlay\"]"));
        Assert.Equal("false", page.Find("[data-slot=\"drawer-viewport\"]").Attribute("data-modal"));
    }

    [Fact]
    public async Task The_page_hears_at_which_of_its_heights_it_was_left_and_of_no_other()
    {
        var page = Render(() => Ui.Drawer.SnapPoints(["31rem", 0.5, 1]).SnapPoint(0.5).OnSnapPointChange(at => _heard.Add(at.ToString()))[Ui.DrawerContent["Tall"]]);

        await page.On("[data-rask-drawer-snapped]").Change("1");
        await page.On("[data-rask-drawer-snapped]").Change("99999px");

        Assert.Equal("31rem 0.5 1", page.Find("dialog").Attribute("data-rask-drawer-snaps"));
        Assert.Equal("0.5", page.Find("dialog").Attribute("data-rask-drawer-snap"));
        Assert.Equal(["1"], _heard);
    }

    [Theory]
    [InlineData("tall")]
    [InlineData("50%")]
    [InlineData("rem")]
    public void A_height_in_no_unit_it_knows_is_refused(string height) =>
        Assert.Contains(height, Assert.Throws<ArgumentException>(() => (Ui.SnapPoint)height).Message, StringComparison.Ordinal);

    [Fact]
    public async Task A_page_that_keeps_whether_a_dialog_is_open_hears_the_trigger_open_it()
    {
        var page = Render(() => Ui.Dialog.Open(false).OnOpenChange(open => _heard.Add(open ? "open" : "shut"))[Ui.DialogTrigger["Open"], Ui.DialogContent["Words"]]);

        await page.On("dialog").Raise("toggle", "{\"newState\":\"open\"}");
        await page.On("dialog").Raise("toggle", "{\"newState\":\"closed\"}");

        Assert.Equal(["open", "shut"], _heard);
    }

    [Fact]
    public void A_trigger_written_inside_another_part_still_keeps_its_dialog_shut()
    {
        var beside = Render(() => Ui.Dialog[Ui.DialogTrigger["Open"], Ui.DialogContent["Words"]]);
        var inside = Render(() => Ui.Dialog[Ui.Attachment[Ui.DialogTrigger["Open"]], Ui.DialogContent["Words"]]);

        Assert.Null(beside.Find("dialog").Attribute("open"));
        Assert.Equal(beside.Find("dialog").Attribute("open"), inside.Find("dialog").Attribute("open"));
        Assert.Equal(beside.Find("dialog").Attribute("data-rask-open"), inside.Find("dialog").Attribute("data-rask-open"));
    }
}
