using System.Text.Json;

namespace Rask.Core.Tests.Live;

/// <summary>
///     What the browser sends for a bound field that waits — <c>.Debounce(…)</c> and <c>.Blur()</c> — and when.
/// </summary>
/// <remarks>
///     Drives the production <c>rask-input.ts</c> in-process on Jint with a clock the fixture moves
///     (<c>BindTimingFixture.ts</c>). Each value sent is written <c>type:value</c>, and a message with no
///     value <c>type:handler</c>.
/// </remarks>
public sealed class BindTimingClientTests
{
    private static JsonElement Run() => ScriptFixture.Run("BindTimingFixture");

    private static string[] Sent(JsonElement root, string name) =>
        [.. root.GetProperty(name).EnumerateArray().Select(value => value.GetString()!)];

    [Fact]
    public void A_debounced_field_says_nothing_while_typed_into_and_sends_one_value_at_the_pause()
    {
        var root = Run();

        var beforePause = Sent(root, "beforePause");
        var atPause = Sent(root, "atPause");
        var afterPause = Sent(root, "afterPause");

        Assert.Empty(beforePause);
        Assert.Equal(["input:Atl"], atPause);
        Assert.Equal(["input:Atl"], afterPause);
    }

    [Fact]
    public void What_a_pause_still_holds_is_sent_ahead_of_the_event_that_follows_and_only_once()
    {
        var root = Run();

        var flushed = Sent(root, "flushed");
        var flushedOnce = Sent(root, "flushedOnce");

        Assert.Equal(["input:At"], flushed);
        Assert.Equal(["input:At"], flushedOnce);
    }

    [Fact]
    public void Leaving_a_debounced_field_sends_what_its_pause_was_holding()
    {
        var root = Run();

        var left = Sent(root, "left");

        Assert.Equal(["input:Atl"], left);
    }

    [Fact]
    public void No_pause_is_counted_while_a_character_is_being_composed()
    {
        var root = Run();

        var composing = Sent(root, "composing");
        var composedTooSoon = Sent(root, "composedTooSoon");
        var composed = Sent(root, "composed");

        Assert.Empty(composing);
        Assert.Empty(composedTooSoon);
        Assert.Equal(["input:あ"], composed);
    }

    [Fact]
    public void A_pause_that_ends_while_the_last_value_is_unanswered_is_held_and_sent_with_the_answer()
    {
        var root = Run();

        var heldAtPause = Sent(root, "heldAtPause");
        var heldSent = Sent(root, "heldSent");

        Assert.Equal(["input:A"], heldAtPause);
        Assert.Equal(["input:A", "input:At"], heldSent);
    }

    [Fact]
    public void A_debounced_field_emptied_by_a_key_sends_what_it_says_now()
    {
        var root = Run();

        var cleared = Sent(root, "cleared");

        Assert.Equal(["input:"], cleared);
    }

    [Fact]
    public void A_field_showing_a_message_reports_its_first_keystroke_once()
    {
        var root = Run();

        var edited = Sent(root, "edited");
        var stillAsked = root.GetProperty("editStillAsked").GetBoolean();

        Assert.Equal(["edit:h9"], edited);
        Assert.False(stillAsked);
    }

    [Fact]
    public void A_handler_that_hears_the_pause_is_sent_nothing_by_typing_leaving_or_the_next_action_and_one_text_at_the_pause()
    {
        var root = Run();

        var whileTyping = Sent(root, "askedWhileTyping");
        var atPause = Sent(root, "askedAtPause");

        Assert.Empty(whileTyping);
        Assert.Equal(["h7:At"], atPause);
    }

    [Fact]
    public void An_input_handler_beside_the_pauses_handler_hears_every_key_and_the_other_the_pause_alone()
    {
        var root = Run();

        var whileTyping = Sent(root, "besideWhileTyping");
        var atPause = Sent(root, "besideAtPause");

        Assert.Equal(["h1:A", "h1:At"], whileTyping);
        Assert.Equal(["h1:A", "h1:At", "h7:At"], atPause);
    }

    [Fact]
    public void The_pauses_handler_counts_no_pause_while_a_character_is_being_composed()
    {
        var root = Run();

        var composing = Sent(root, "askedComposing");
        var composed = Sent(root, "askedComposed");

        Assert.Empty(composing);
        Assert.Equal(["h7:あ"], composed);
    }

    [Fact]
    public void A_field_bound_on_blur_says_nothing_while_typed_into_and_is_sent_once_ahead_of_what_follows()
    {
        var root = Run();

        var typed = Sent(root, "typedIntoBlur");
        var committed = Sent(root, "committedOnce");

        Assert.Empty(typed);
        Assert.Equal(["change:At"], committed);
    }

    [Fact]
    public void The_change_the_browser_fires_for_a_value_already_sent_is_not_sent_again()
    {
        var root = Run();

        var duplicate = root.GetProperty("duplicate").GetBoolean();
        var askedAgain = root.GetProperty("askedAgain").GetBoolean();
        var changedSince = root.GetProperty("changedSince").GetBoolean();

        Assert.True(duplicate);
        Assert.False(askedAgain);
        Assert.False(changedSince);
    }

    [Fact]
    public void A_change_the_browser_fires_first_is_the_hosts_to_send_and_leaves_nothing_to_flush()
    {
        var root = Run();

        var ownedByHost = root.GetProperty("ownedByHost").GetBoolean();
        var afterNativeChange = Sent(root, "afterNativeChange");

        Assert.False(ownedByHost);
        Assert.Empty(afterNativeChange);
    }

    [Fact]
    public void A_field_left_by_a_press_says_nothing_while_the_button_is_held_and_goes_once_ahead_of_the_click()
    {
        var root = Run();

        var whileHeld = Sent(root, "whileHeld");
        var withTheClick = Sent(root, "withTheClick");

        Assert.False(root.GetProperty("hostSendsWhileHeld").GetBoolean());
        Assert.Empty(whileHeld);
        Assert.Equal(["change:A"], withTheClick);
    }

    [Fact]
    public void A_field_left_by_a_press_on_nothing_is_sent_once_as_the_button_comes_up()
    {
        var root = Run();

        var asReleased = Sent(root, "asReleased");
        var afterRelease = Sent(root, "afterRelease");
        var once = Sent(root, "afterReleaseOnce");

        Assert.Empty(asReleased);
        Assert.Equal(["change:A"], afterRelease);
        Assert.Equal(["change:A"], once);
    }

    [Fact]
    public void A_value_the_presses_own_handler_was_sent_after_is_not_sent_again_as_the_field_is_left()
    {
        var root = Run();

        var sent = Sent(root, "sentByThePress");

        Assert.False(root.GetProperty("heardByThePress").GetBoolean());
        Assert.Equal(["change:A"], sent);
    }
}
