using System.Text.Json;

namespace Rask.Core.Tests.Live;

/// <summary>
///     A form that is submitting takes no second submit: Livewire's <c>wire:submit</c> rule.
/// </summary>
/// <remarks>
///     Drives the production <c>rask-submitting.ts</c> and <c>rask-morph.ts</c> in-process on Jint against a
///     stub DOM with a fake clock (<c>FormSubmittingFixture.ts</c>). The hosts' wiring — the press holds, the ack
///     releases — is covered in a real browser by <c>FormSubmitInFlightTests</c>.
/// </remarks>
public sealed class FormSubmittingTests
{
    private static JsonElement Run() => ScriptFixture.Run("FormSubmittingFixture");

    [Fact]
    public void At_the_press_the_submit_buttons_are_disabled_and_the_fields_readonly()
    {
        var root = Run();

        var atPress = root.GetProperty("atPress");

        Assert.False(root.GetProperty("before").GetBoolean());
        Assert.True(atPress.GetProperty("submitting").GetBoolean());
        Assert.True(atPress.GetProperty("submitButtonsDisabled").GetBoolean());
        Assert.True(atPress.GetProperty("fieldsReadonly").GetBoolean());
        Assert.True(atPress.GetProperty("plainButtonLive").GetBoolean());
        Assert.True(atPress.GetProperty("restUntouched").GetBoolean());
        Assert.True(atPress.GetProperty("owned").GetBoolean());
    }

    [Fact]
    public void A_second_submit_while_the_first_is_in_flight_is_refused()
    {
        var root = Run();

        var refused = root.GetProperty("secondRefused").GetBoolean();
        var next = root.GetProperty("takesTheNextSubmit").GetBoolean();

        Assert.True(refused);
        Assert.True(next, "a released form refused the next submit.");
    }

    [Fact]
    public void A_render_mid_flight_keeps_the_hold_and_its_word_is_what_the_control_gets_after()
    {
        var root = Run();

        var midFlight = root.GetProperty("midFlight");
        var after = root.GetProperty("afterRelease");

        Assert.True(midFlight.GetProperty("stillDisabled").GetBoolean());
        Assert.True(midFlight.GetProperty("restRendered").GetBoolean());
        Assert.False(after.GetProperty("submitting").GetBoolean());
        Assert.True(after.GetProperty("buttonsBack").GetBoolean());
        Assert.True(after.GetProperty("renderedDisabledKept").GetBoolean());
        Assert.True(after.GetProperty("fieldsBack").GetBoolean());
        Assert.True(after.GetProperty("disowned").GetBoolean());
    }

    [Fact]
    public void What_the_render_wrote_before_the_press_stays_the_renders()
    {
        var root = Run();

        var kept = root.GetProperty("renderedKept").GetBoolean();

        Assert.True(kept);
    }

    [Fact]
    public void A_field_a_render_asks_to_have_corrected_mid_flight_is_handed_back_and_the_rest_stay_held()
    {
        var root = Run();

        var handedBack = root.GetProperty("handedBack");
        var renderedReadonly = root.GetProperty("handedBackKeepsRenderedReadonly").GetBoolean();
        var byTheDiff = root.GetProperty("handedBackByTheDiff").GetBoolean();

        Assert.True(handedBack.GetProperty("wrongEditable").GetBoolean(), "the field asked to be corrected stayed readonly.");
        Assert.True(byTheDiff, "the diff's attribute did not hand the field back.");
        Assert.True(handedBack.GetProperty("rightHeld").GetBoolean());
        Assert.True(handedBack.GetProperty("buttonHeld").GetBoolean());
        Assert.True(renderedReadonly);
    }

    [Fact]
    public void A_form_is_held_for_as_long_as_its_save_takes_and_let_go_when_what_it_sent_is()
    {
        var root = Run();

        var held = root.GetProperty("heldForTenMinutes").GetBoolean();
        var released = root.GetProperty("letGoReleased").GetBoolean();

        Assert.True(held, "a second submit was taken while the first was still running.");
        Assert.True(released);
    }

    // A save faster than the hand is over before the second click of the pair: the form is free again, the gesture is not.
    [Theory]
    [InlineData("doubleClick", new[] { true, false, false })]
    [InlineData("twoClicks", new[] { true, true })]
    [InlineData("heldEnter", new[] { true, false })]
    [InlineData("assistive", new[] { true, true })]
    public void One_gesture_submits_once_and_a_press_of_its_own_always_does(string gesture, bool[] goes)
    {
        var gestures = Run().GetProperty("gestures");

        var went = gestures.GetProperty(gesture).EnumerateArray().Select(static each => each.GetBoolean());

        Assert.Equal(goes, went);
    }

    [Fact]
    public void A_key_held_on_a_button_submits_once_and_a_second_click_whose_first_submitted_nothing_goes()
    {
        var gestures = Run().GetProperty("gestures");

        var held = gestures.GetProperty("heldOnAButton").GetBoolean();
        var pressedAgain = gestures.GetProperty("enterAgain").GetBoolean();
        var secondAlone = gestures.GetProperty("secondAlone").GetBoolean();

        Assert.False(held);
        Assert.True(pressedAgain);
        Assert.True(secondAlone);
    }
}
