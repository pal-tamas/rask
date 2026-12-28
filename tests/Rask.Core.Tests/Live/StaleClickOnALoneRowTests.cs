using System.Text.Json;
using Rask.Core.Components;
using Rask.Core.Live;
using Rask.Core.Messaging;

#pragma warning disable RASK014 // the test owns the root it re-renders; there is no parent to build it

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

// A list of one row whose row is taken away and another put in its place, while a press on the first row's
// Delete is on its way. Among the handlers one lambda made, the row is found by what tells the rows of a page
// apart — and with one row on each page nothing does: every captured value was the same among the siblings of
// its walk, because there were no siblings. Read as "nothing tells them apart, so any will do", the press on
// Amsterdam's Delete deleted Berlin. A value is ignored only when a page shows it shared by rows it does not tell
// apart; with no such page it has to be the same, and here it is not, so nothing runs.
public partial class StaleClickOnALoneRowTests
{
    // What a render works out for all of its rows: new in every render, and never equal to the one before.
    private sealed class Walk(int number)
    {
        internal int Number { get; } = number;
    }

    [Fact]
    public async Task A_press_on_the_only_row_after_another_row_took_its_place_runs_nothing()
    {
        string[] rows = ["Amsterdam"];
        var walks = 0;
        var deleted = new List<string>();
        var page = new StubComponent(() =>
        {
            var walk = new Walk(++walks);
            return [Div[rows.Select(row => Button.Key(row).OnClick(() => deleted.Add(row + " in walk " + walk.Number))[row])]];
        });
        using var cache = new SessionRenderCache();
        Render(cache, page);
        rows = ["Berlin"];
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync("h0", JsonDocument.Parse("""{"id":"h0","type":"click","v":0}""").RootElement);

        Assert.False(ran);
        Assert.Empty(deleted);
    }

    [Fact]
    public async Task A_press_on_the_only_row_after_the_list_went_from_two_rows_to_another_one_runs_nothing()
    {
        string[] rows = ["Amsterdam", "Athens"];
        var walks = 0;
        var deleted = new List<string>();
        var page = new StubComponent(() =>
        {
            var walk = new Walk(++walks);
            return [Div[rows.Select(row => Button.Key(row).OnClick(() => deleted.Add(row + " in walk " + walk.Number))[row])]];
        });
        using var cache = new SessionRenderCache();
        Render(cache, page);
        rows = ["Berlin"];
        Render(cache, page);

        var first = await page.TryInvokeHandlerAsync("h0", JsonDocument.Parse("""{"id":"h0","type":"click","v":0}""").RootElement);
        var second = await page.TryInvokeHandlerAsync("h1", JsonDocument.Parse("""{"id":"h1","type":"click","v":0}""").RootElement);

        Assert.False(first);
        Assert.False(second);
        Assert.Empty(deleted);
    }

    // The row that stays after its neighbour left: the page it was read from had two rows, which shows the render's
    // working-out shared by both, so the one row left is still told by its row alone.
    [Fact]
    public async Task A_press_on_a_row_whose_neighbour_left_still_reaches_it_when_it_is_the_only_row_left()
    {
        string[] rows = ["Amsterdam", "Athens"];
        var walks = 0;
        var deleted = new List<string>();
        var page = new StubComponent(() =>
        {
            var walk = new Walk(++walks);
            return [Div[rows.Select(row => Button.Key(row).OnClick(() => deleted.Add(row + " in walk " + walk.Number))[row])]];
        });
        using var cache = new SessionRenderCache();
        Render(cache, page);
        rows = ["Amsterdam"];
        Render(cache, page);
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync("h0", JsonDocument.Parse("""{"id":"h0","type":"click","v":0}""").RootElement);

        Assert.True(ran);
        Assert.Equal(["Amsterdam in walk 3"], deleted);
    }

    // The same delegate on every row (a method group, a lambda over the component alone) is the same handler — but
    // a press acts only on the row it was pressed on, and that row is gone.
    [Fact]
    public async Task A_press_on_a_keyed_row_whose_handler_is_one_delegate_runs_nothing_once_another_row_took_its_place()
    {
        string[] rows = ["Amsterdam"];
        var removed = 0;
        Action remove = () => removed++;
        var page = new StubComponent(() => [Div[rows.Select(row => Button.Key(row).OnClick(remove)[row])]]);
        using var cache = new SessionRenderCache();
        Render(cache, page);
        rows = ["Berlin"];
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync("h0", Click("h0"));

        Assert.False(ran);
        Assert.Equal(0, removed);
    }

    // One button over "the current item", unkeyed: the item it was pressed over was replaced, so nothing runs.
    [Fact]
    public async Task A_lone_unkeyed_button_over_an_item_that_was_replaced_runs_nothing()
    {
        var current = 1;
        var approved = new List<int>();
        var page = new StubComponent(() =>
        {
            var item = current;
            return [Div[Button.OnClick(() => approved.Add(item))["approve"]]];
        });
        using var cache = new SessionRenderCache();
        Render(cache, page);
        current = 2;
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync("h0", Click("h0"));

        Assert.False(ran);
        Assert.Empty(approved);
    }

    // Rask's own toasts (the UI kit off): the close of a toast that went is not the close of the one that came.
    [Fact]
    public async Task A_close_pressed_on_a_built_in_toast_that_was_replaced_closes_nothing()
    {
        IReadOnlyList<ToastMessage> showing = [new ToastMessage(1, ToastLevel.Success, "Saved")];
        var dismissed = new List<int>();
        var page = new StubComponent(() => [DefaultToasts.Render(showing, dismissed.Add, top: false, align: "end")]);
        using var cache = new SessionRenderCache();
        Render(cache, page);
        showing = [new ToastMessage(2, ToastLevel.Success, "Saved again")];
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync("h0", Click("h0"));

        Assert.False(ran);
        Assert.Empty(dismissed);
    }

    [Fact]
    public async Task A_close_pressed_on_a_built_in_toast_still_there_closes_it()
    {
        IReadOnlyList<ToastMessage> showing = [new ToastMessage(1, ToastLevel.Success, "Saved")];
        var dismissed = new List<int>();
        var page = new StubComponent(() => [DefaultToasts.Render(showing, dismissed.Add, top: false, align: "end")]);
        using var cache = new SessionRenderCache();
        Render(cache, page);
        showing = [new ToastMessage(2, ToastLevel.Info, "Sent"), showing[0]];
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync("h0", Click("h0"));

        Assert.True(ran);
        Assert.Equal([1], dismissed);
    }

    // Nothing ran, and the person is told why: "This changed meanwhile." ("Közben megváltozott." in Hungarian).
    [Fact]
    public async Task A_press_that_ran_nothing_says_the_page_changed_meanwhile()
    {
        using var toasts = Toast.Fake();
        string[] rows = ["Amsterdam"];
        var page = new StubComponent(() => [Div[rows.Select(row => Button.Key(row).OnClick(() => _ = row)[row])]]);
        using var cache = new SessionRenderCache();
        Render(cache, page);
        rows = ["Berlin"];
        Render(cache, page);

        await page.TryInvokeHandlerAsync("h0", Click("h0"));

        toasts.Shown("This changed meanwhile.").Once();
    }

    // An event the browser raised by itself — a toast's time running out — is nobody's press, and tells nobody.
    [Fact]
    public async Task An_unasked_event_that_ran_nothing_says_nothing()
    {
        using var toasts = Toast.Fake();
        string[] rows = ["Amsterdam"];
        var page = new StubComponent(() => [Div[rows.Select(row => Button.Key(row).OnClick(() => _ = row)[row])]]);
        using var cache = new SessionRenderCache();
        Render(cache, page);
        rows = ["Berlin"];
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync(
            "h0", JsonDocument.Parse("""{"id":"h0","type":"click","v":0,"unasked":true}""").RootElement);

        Assert.False(ran);
        toasts.Shown("This changed meanwhile.").Never();
    }

    // A close (data-rask-dismiss) pressed on the page before its toast left: what it closes is closed. A close that ran
    // nothing on what is still there is told as any press is.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task A_close_pressed_on_what_has_left_says_nothing(bool stays, int told)
    {
        using var toasts = Toast.Fake();
        var said = "Saved 1.";
        var first = Card();
        var second = stays ? first : Card();
        var shown = first;
        var page = new StubComponent(() => [Div[shown]]);
        using var cache = new SessionRenderCache();
        Render(cache, page);
        (shown, said) = (second, "Saved 2.");
        page.StateHasChanged();
        shown.StateHasChanged();
        Render(cache, page);

        var ran = await page.TryInvokeHandlerAsync(
            "h0", JsonDocument.Parse("""{"id":"h0","type":"click","v":0,"closes":true}""").RootElement);

        Assert.False(ran);
        Assert.Equal(told, toasts.Shown("This changed meanwhile.").Count);

        StubComponent Card() => new(() =>
        {
            var text = said;
            return Button.OnClick(() => _ = text)["Close"];
        });
    }

    private static JsonElement Click(string id) =>
        JsonDocument.Parse($$"""{"id":"{{id}}","type":"click","v":0}""").RootElement;

    // Renders, and says the browser was sent the result.
    private static void Render(SessionRenderCache cache, Component page)
    {
        string html;
        using (FrameSinkScope.Push(cache.PrepareCurrentBuffer()))
        {
            html = page.RenderAsLiveRoot();
        }

        cache.TryComputeDiff([], out _, html);
        page.HandlersSent();
    }
}
