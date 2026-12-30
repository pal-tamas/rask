using System.Text.Json;

namespace Rask.Core.Tests.Live;

/// <summary>
///     What a page that arrives while the reader presses waits for, and what ends the wait: a press, not a hold.
/// </summary>
/// <remarks>
///     Drives the production <c>rask-press.ts</c> in-process on Jint with a clock the fixture moves
///     (<c>PressedFixture.ts</c>). What the browser makes of it is <c>PressedTests</c> (E2E), over both transports and in
///     WebAssembly.
/// </remarks>
public sealed class PressedClientTests
{
    private static JsonElement Run() => ScriptFixture.Run("PressedFixture");

    private static string[] Yes(JsonElement root, string name) =>
        [.. root.GetProperty(name).EnumerateObject().Where(static entry => entry.Value.GetBoolean()).Select(static entry => entry.Name)];

    [Fact]
    public void A_page_waits_for_a_press_on_what_a_click_acts_on_and_for_no_other()
    {
        var root = Run();

        var held = Yes(root, "held");

        Assert.Equal(["button", "iconInButton", "link", "handler"], held);
    }

    [Fact]
    public void A_press_is_over_after_a_second_as_the_pointer_drags_and_as_the_page_or_the_button_goes()
    {
        var root = Run();

        var ended = Yes(root, "ended");

        Assert.Equal(root.GetProperty("ended").EnumerateObject().Select(static entry => entry.Name), ended);
        Assert.Equal(8, ended.Length);
        Assert.True(root.GetProperty("keptByAShake").GetBoolean(), "a hand that shakes ended its press");
    }

    [Fact]
    public void What_waited_is_drawn_after_the_click_and_the_submit_it_raises()
    {
        var root = Run();

        var order = root.GetProperty("mouse").EnumerateArray().Select(static entry => entry.GetString()).ToArray();

        Assert.Equal(["click", "submit", "page"], order);
    }

    [Fact]
    public void A_fingers_click_is_waited_for_after_it_lifts_and_not_for_ever()
    {
        var root = Run();

        var lifted = root.GetProperty("fingerLifted").GetBoolean();

        Assert.True(lifted, "the page was drawn between the finger lifting and its click");
        Assert.False(root.GetProperty("fingerClicked").GetBoolean());
        Assert.False(root.GetProperty("fingerWithoutAClick").GetBoolean());
        Assert.True(root.GetProperty("afterAScriptsClick").GetBoolean(), "a script's click ended the reader's press");
    }

    [Fact]
    public void The_space_bar_presses_until_it_comes_up_and_Enter_does_not()
    {
        var root = Run();

        var space = root.GetProperty("space").GetBoolean();

        Assert.True(space);
        Assert.False(root.GetProperty("spaceUp").GetBoolean());
        Assert.False(root.GetProperty("enter").GetBoolean());
        Assert.False(root.GetProperty("spaceInAField").GetBoolean());
    }
}
