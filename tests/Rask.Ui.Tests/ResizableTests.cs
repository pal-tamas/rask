using Rask.Testing;

namespace UiTests;

public sealed partial class ResizableTests : ComponentTest
{
    [Fact]
    public void Panels_take_what_they_say_and_share_what_is_left()
    {
        var page = Render(() => Ui.ResizablePanelGroup[
            Ui.ResizablePanel.DefaultSize(40).MinSize(20)["One"], Ui.ResizableHandle, Ui.ResizablePanel["Two"], Ui.ResizableHandle, Ui.ResizablePanel["Three"]]);

        var panels = page.FindAll("[data-slot=\"resizable-panel\"]");

        Assert.Equal(["flex:40 1 0px", "flex:30 1 0px", "flex:30 1 0px"], panels.Select(static p => p.Attribute("style")!.Split(';')[0]));
        Assert.Equal(["20 100", "0 100", "0 100"], panels.Select(static p => p.Attribute("data-rask-panel")));
    }

    [Fact]
    public void A_line_stands_across_the_way_its_panels_do_and_is_reached_by_the_keyboard()
    {
        var page = Render(() => Ui.ResizablePanelGroup.Vertical[Ui.ResizablePanel["Over"], Ui.ResizableHandle.WithHandle(), Ui.ResizablePanel["Under"]]);

        var line = page.Find("[role=\"separator\"]");

        Assert.Equal("vertical", page.Find("[data-slot=\"resizable-panel-group\"]").Attribute("aria-orientation"));
        Assert.Equal("horizontal", line.Attribute("aria-orientation"));
        Assert.Equal("0", line.Attribute("tabindex"));
        Assert.Single(page.FindAll("[role=\"separator\"] > div"));
    }
}
