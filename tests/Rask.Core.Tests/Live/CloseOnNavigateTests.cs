using System.Text.Json;

namespace Rask.Core.Tests.Live;

/// <summary>
///     What the reader had open over the page — a menu, a popover, a flyout of the layout — closes when the app
///     navigates, and stays when the page only moved its own query.
/// </summary>
/// <remarks>
///     Drives the production <c>rask-close-on-navigate.ts</c> and <c>rask-navigated.ts</c> (with
///     <c>rask-persist.ts</c>, which shares the signal) in-process on Jint (<c>CloseOnNavigateFixture.ts</c>). A
///     layout's flyout and dropdown closed by a link in a real browser is <c>OverlaysCloseOnNavigateTests</c> in
///     <c>Rask.Server.E2E.Tests</c>.
/// </remarks>
public sealed class CloseOnNavigateTests
{
    private static JsonElement Run() => ScriptFixture.Run("CloseOnNavigateFixture");

    private static void AssertClosed(JsonElement state)
    {
        Assert.False(state.GetProperty("menu").GetBoolean());
        Assert.False(state.GetProperty("bare").GetBoolean());
        Assert.False(state.GetProperty("hint").GetBoolean());
        Assert.False(state.GetProperty("flyout").GetBoolean());
        Assert.False(state.GetProperty("drawer").GetBoolean());
    }

    private static void AssertAllOpen(JsonElement state)
    {
        Assert.True(state.GetProperty("menu").GetBoolean());
        Assert.True(state.GetProperty("bare").GetBoolean());
        Assert.True(state.GetProperty("hint").GetBoolean());
        Assert.True(state.GetProperty("toast").GetBoolean());
        Assert.True(state.GetProperty("flyout").GetBoolean());
        Assert.True(state.GetProperty("inline").GetBoolean());
        Assert.True(state.GetProperty("drawer").GetBoolean());
    }

    [Fact]
    public void A_navigation_to_another_page_closes_every_open_popover_and_modal_dialog_and_the_drawer()
    {
        var root = Run();

        var pushed = root.GetProperty("pushed");

        AssertClosed(pushed);
    }

    // Closed, it told its page that the reader had closed it, and the page took `?edit=new` off the address it had just been opened at.
    [Fact]
    public void What_the_new_page_itself_has_open_stays_and_goes_with_that_page()
    {
        var root = Run();

        var newPages = root.GetProperty("newPages");
        var nextPage = root.GetProperty("nextPage");

        Assert.Equal((true, true, false), (newPages.GetProperty("flyout").GetBoolean(), newPages.GetProperty("menu").GetBoolean(), newPages.GetProperty("bare").GetBoolean()));
        Assert.Equal((false, false), (nextPage.GetProperty("flyout").GetBoolean(), nextPage.GetProperty("menu").GetBoolean()));
    }

    [Fact]
    public void A_manual_popover_a_non_modal_dialog_and_a_closed_popover_are_left_as_they_were()
    {
        var root = Run();

        var pushed = root.GetProperty("pushed");

        Assert.True(pushed.GetProperty("toast").GetBoolean());
        Assert.True(pushed.GetProperty("inline").GetBoolean());
        Assert.Equal(0, pushed.GetProperty("closedHides").GetInt32());
    }

    [Fact]
    public void A_query_the_page_set_or_a_link_moved_on_the_same_page_closes_nothing()
    {
        var root = Run();

        var query = root.GetProperty("query");
        var sameQuery = root.GetProperty("sameQuery");

        AssertAllOpen(query);
        AssertAllOpen(sameQuery);
    }

    [Fact]
    public void A_redirect_and_a_back_to_another_path_close_them()
    {
        var root = Run();

        var redirected = root.GetProperty("redirected");
        var back = root.GetProperty("back");

        AssertClosed(redirected);
        AssertClosed(back);
    }

    [Fact]
    public void A_back_the_reader_called_off_closes_nothing()
    {
        var root = Run();

        var calledOff = root.GetProperty("calledOff");

        AssertAllOpen(calledOff);
    }

    [Fact]
    public void A_press_on_a_link_to_the_page_already_shown_closes_them_once_the_click_has_reached_the_link()
    {
        var root = Run();

        var atOnce = root.GetProperty("pressedAtOnce");
        var after = root.GetProperty("pressedAfter");

        Assert.True(atOnce.GetProperty("menu").GetBoolean());
        Assert.True(atOnce.GetProperty("flyout").GetBoolean());
        AssertClosed(after);
    }

    [Fact]
    public void A_fragment_another_origin_a_modified_press_or_another_query_closes_nothing_on_the_press()
    {
        var root = Run();

        var others = root.GetProperty("otherLinks");

        AssertAllOpen(others);
    }
}
