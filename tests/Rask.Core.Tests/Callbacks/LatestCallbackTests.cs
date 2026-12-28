using System.Text.Json;
using System.Text.RegularExpressions;
using Rask.Core.Live;

#pragma warning disable RASK014 // the test owns the root it re-renders; there is no parent to build it

namespace Rask.Core.Tests.Callbacks;

using static Rask.Markup;

/// <summary>
///     A press runs the callback of the page's last render, whatever drew the control: a component whose only changed
///     input is a callback is not drawn again, and what it drew runs the new callback all the same.
/// </summary>
public partial class LatestCallbackTests : ComponentTest
{
    // A row read anew by every render: another object, at another version.
    private sealed class Row(int id, int version)
    {
        public int Id { get; } = id;

        public int Version { get; } = version;
    }

    [Fact]
    public async Task A_press_runs_the_callback_of_the_last_render_on_a_component_that_was_not_drawn_again()
    {
        var row = new Row(1, 1);
        var pressed = new List<int>();
        var view = new StubComponent(() =>
        {
            var shown = row;
            return Div[LatestPress.OnPress(() => pressed.Add(shown.Version))];
        });
        Ship(view);
        var drawn = LatestPress.Drawn;

        row = new Row(1, 2);
        await Press(view, Ship(view));

        Assert.Equal([2], pressed);
        Assert.Equal(drawn, LatestPress.Drawn);
    }

    [Fact]
    public async Task A_callback_handed_on_through_two_components_that_were_not_drawn_again_is_the_latest()
    {
        var row = new Row(1, 1);
        var pressed = new List<int>();
        var view = new StubComponent(() =>
        {
            var shown = row;
            return Div[LatestCard.OnPress(() => pressed.Add(shown.Version))];
        });
        Ship(view);
        var drawn = (LatestCard.Drawn, LatestPress.Drawn);

        row = new Row(1, 2);
        await Press(view, Ship(view));

        Assert.Equal([2], pressed);
        Assert.Equal(drawn, (LatestCard.Drawn, LatestPress.Drawn));
    }

    [Fact]
    public async Task A_callback_with_an_argument_written_before_the_key_is_the_latest()
    {
        var row = new Row(1, 1);
        var picked = new List<(int Version, int Value)>();
        var view = new StubComponent(() =>
        {
            var shown = row;
            return Div[LatestPick.OnPick(value => picked.Add((shown.Version, value))).Key(shown.Id)];
        });
        Ship(view);
        Ship(view);

        row = new Row(1, 3);
        await Press(view, Ship(view));

        Assert.Equal([(3, 7)], picked);
    }

    [Fact]
    public async Task A_callback_that_becomes_asynchronous_is_the_latest()
    {
        var later = false;
        var ran = new List<string>();
        var view = new StubComponent(() => Div[
            later
                ? LatestPress.OnPress(async () =>
                {
                    await Task.Yield();
                    ran.Add("later");
                })
                : LatestPress.OnPress(() => ran.Add("first"))
        ]);
        Ship(view);

        later = true;
        await Press(view, Ship(view));

        Assert.Equal(["later"], ran);
    }

    [Fact]
    public void A_callback_that_comes_or_goes_draws_the_component_again()
    {
        var wired = false;
        var view = new StubComponent(() => Div[wired ? LatestPress.OnPress(() => { }) : LatestPress]);
        var without = Ship(view);
        wired = true;
        var with = Ship(view);
        wired = false;

        var gone = Ship(view);

        Assert.DoesNotContain("<button", without, StringComparison.Ordinal);
        Assert.Contains("<button", with, StringComparison.Ordinal);
        Assert.DoesNotContain("<button", gone, StringComparison.Ordinal);
    }

    [Fact]
    public void A_function_a_component_draws_with_is_asked_again_with_its_parent()
    {
        var filter = "a";
        var view = new StubComponent(() =>
        {
            var now = filter;
            return Div[LatestLink.Href(page => $"/{now}/{page}")];
        });
        Ship(view);

        filter = "b";
        var html = Ship(view);

        Assert.Contains("href=\"/b/1\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_press_from_the_page_before_the_callback_moved_to_another_row_runs_nothing()
    {
        var row = new Row(1, 1);
        var pressed = new List<int>();
        var view = new StubComponent(() =>
        {
            var shown = row;
            return Div[LatestPress.OnPress(() => pressed.Add(shown.Id))];
        });
        var html = Ship(view);

        row = new Row(2, 1);
        Ship(view);
        var ran = await Press(view, html, version: 0);

        Assert.False(ran);
        Assert.Empty(pressed);
    }

    [Fact]
    public async Task A_press_from_an_older_page_never_runs_another_action_drawn_under_the_same_key()
    {
        var archive = false;
        var ran = new List<string>();
        var view = new StubComponent(() => Div[
            archive
                ? LatestPress.Key("action").OnPress(() => ran.Add("archived"))
                : LatestPress.Key("action").OnPress(() => ran.Add("deleted"))
        ]);
        var html = Ship(view);

        archive = true;
        Ship(view);
        var heard = await Press(view, html, version: 0);

        Assert.False(heard);
        Assert.Empty(ran);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_callback_of_two_arguments_is_the_latest(bool keyed, bool asynchronous)
    {
        var row = new Row(1, 1);
        var moved = new List<(int Version, int From, string To)>();
        var view = new StubComponent(() =>
        {
            var shown = row;
            var move = asynchronous
                ? LatestMove.OnMove(async (from, to) =>
                {
                    await Task.Yield();
                    moved.Add((shown.Version, from, to));
                })
                : LatestMove.OnMove((from, to) => moved.Add((shown.Version, from, to)));
            return Div[keyed ? move.Key(shown.Id) : move];
        });
        Ship(view);
        Ship(view);

        row = new Row(1, 3);
        await Press(view, Ship(view));

        Assert.Equal([(3, 7, "b")], moved);
    }

    [Fact]
    public void A_callback_of_one_argument_or_two_that_goes_draws_the_component_again()
    {
        var wired = true;
        var view = new StubComponent(() => Div[
            wired ? LatestMove.OnMove((_, _) => { }) : LatestMove,
            wired ? LatestPick.OnPick(_ => { }) : LatestPick
        ]);
        var with = Ship(view);
        wired = false;

        var gone = Ship(view);

        Assert.Equal(2, Regex.Count(with, "<button", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.DoesNotContain("<button", gone, StringComparison.Ordinal);
    }

    // As a session draws it: a component nothing changed is served from its last frame, and its handlers are named again
    // from that.
    [Fact]
    public async Task A_component_served_from_its_last_frame_runs_the_latest_callback()
    {
        using var cache = new SessionRenderCache();
        var row = new Row(1, 1);
        var pressed = new List<int>();
        var view = new StubComponent(() =>
        {
            var shown = row;
            return Div[LatestPress.OnPress(() => pressed.Add(shown.Version))];
        });
        Send(cache, view);
        Send(cache, view);
        var drawn = LatestPress.Drawn;

        row = new Row(1, 2);
        await Press(view, Send(cache, view));
        row = new Row(1, 3);
        await Press(view, Send(cache, view));

        Assert.Equal([2, 3], pressed);
        Assert.Equal(drawn, LatestPress.Drawn);
    }

    private static string Send(SessionRenderCache cache, Component view)
    {
        string html;
        using (FrameSinkScope.Push(cache.PrepareCurrentBuffer()))
        {
            html = view.RenderAsLiveRoot();
        }

        cache.TryComputeDiff([], out _, html);
        view.HandlersSent();
        return html;
    }

    private static string Ship(Component view)
    {
        var html = view.RenderAsLiveRoot();
        view.HandlersSent();
        return html;
    }

    private static async Task<bool> Press(Component view, string html, int? version = null)
    {
        var id = Regex.Match(html, "data-rask-on-click=\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value;
        using var payload = JsonDocument.Parse(version is { } v ? $"{{\"type\":\"click\",\"v\":{v}}}" : "{\"type\":\"click\"}");
        return await view.TryInvokeHandlerAsync(id, payload.RootElement);
    }
}

/// <summary>A button of its own that hands its callback straight to the element; none without one.</summary>
internal sealed partial class LatestPress : Component
{
    [ThreadStatic] private static int _drawn;

    internal static int Drawn => _drawn;

    public Callback OnPress { get; set; }

    protected override Component? Render()
    {
        _drawn++;
        return OnPress.HasValue ? Button.OnClick(OnPress)["press"] : Span["nothing to press"];
    }
}

/// <summary>A card that hands its callback on to the button inside it.</summary>
internal sealed partial class LatestCard : Component
{
    [ThreadStatic] private static int _drawn;

    internal static int Drawn => _drawn;

    public Callback OnPress { get; set; }

    protected override Component? Render()
    {
        _drawn++;
        return Div.Class("latest-pressable")[LatestPress.OnPress(OnPress)];
    }
}

/// <summary>A button whose callback takes the value it was drawn with.</summary>
internal sealed partial class LatestPick : Component
{
    public Callback<int> OnPick { get; set; }

    protected override Component? Render()
    {
        var pick = OnPick;
        return pick.HasValue ? Button.OnClick(() => pick.Invoke(7))["pick"] : Span["nothing to pick"];
    }
}

/// <summary>A button whose callback takes where it was and where it goes.</summary>
internal sealed partial class LatestMove : Component
{
    public Callback<int, string> OnMove { get; set; }

    protected override Component? Render()
    {
        var move = OnMove;
        return move.HasValue ? Button.OnClick(() => move.Invoke(7, "b"))["move"] : Span["nowhere to move"];
    }
}

/// <summary>A link whose address a function answers as it is drawn.</summary>
internal sealed partial class LatestLink : Component
{
    public Fn<int, string>? Href { get; set; }

    protected override Component? Render() => A.Href(Href is { } href ? href.Invoke(1) : "#")["next"];
}
