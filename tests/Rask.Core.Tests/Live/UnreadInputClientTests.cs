using System.Text.Json;

namespace Rask.Core.Tests.Live;

/// <summary>
///     What the browser sends for a number, date or time input holding text it will not hand over, and what
///     becomes of a submit the browser refuses over one.
/// </summary>
/// <remarks>
///     Drives the production <c>rask-input.ts</c> in-process on Jint (<c>UnreadInputFixture.ts</c>). Each frame
///     is written <c>type:value</c>, with <c>!kind</c> after it when it says the field held text back.
///     The browser half is <c>NumberInputReadTests</c>.
/// </remarks>
public sealed class UnreadInputClientTests
{
    private static JsonElement Run() => ScriptFixture.Run("UnreadInputFixture");

    private static string[] Sent(JsonElement root, string name) =>
        [.. root.GetProperty(name).EnumerateArray().Select(value => value.GetString()!)];

    [Fact]
    public void A_number_field_holding_text_back_says_so_in_the_frame_the_next_action_carries()
    {
        var root = Run();

        var sent = Sent(root, "heldBackBeforeAClick");

        Assert.Equal(["change:!number", "click:save"], sent);
    }

    [Fact]
    public void A_number_that_reads_and_a_text_field_say_nothing_of_the_kind()
    {
        var root = Run();

        var sent = Sent(root, "readableSaysNothing");

        Assert.Equal(["change:12", "change:", "click:save"], sent);
    }

    [Fact]
    public void A_date_and_a_time_half_typed_name_their_own_kind()
    {
        var root = Run();

        var sent = Sent(root, "aDateAndATime");

        Assert.Equal(["change:!date", "change:!time", "click:save"], sent);
    }

    [Fact]
    public void A_live_field_says_so_when_its_pause_sends_it()
    {
        var root = Run();

        var sent = Sent(root, "liveAtItsPause");

        Assert.Equal(["input:!number"], sent);
    }

    [Fact]
    public void A_field_bound_on_blur_is_sent_once_as_it_is_left_though_the_browser_fires_no_change()
    {
        var root = Run();

        var beforeLeaving = Sent(root, "beforeLeaving");
        var onLeaving = Sent(root, "onLeaving");
        var afterLeaving = Sent(root, "afterLeaving");
        var leavingAReadableField = Sent(root, "leavingAReadableField");

        Assert.Empty(beforeLeaving);
        Assert.Equal(["change:!number"], onLeaving);
        Assert.Equal(["click:save"], afterLeaving);
        Assert.Empty(leavingAReadableField);
    }

    [Fact]
    public void A_submit_the_browser_refuses_over_an_unread_field_goes_anyway_with_the_field_ahead_of_it()
    {
        var root = Run();

        var bubbleCalledOff = root.GetProperty("bubbleCalledOff").GetBoolean();
        var beforeItsTask = Sent(root, "beforeItsTask");
        var submittedAnyway = Sent(root, "submittedAnyway");

        Assert.True(bubbleCalledOff);
        Assert.Empty(beforeItsTask);
        Assert.Equal(["change:!number", "submit:form"], submittedAnyway);
    }

    [Fact]
    public void A_fraction_in_a_field_with_no_step_of_its_own_is_submitted_with_its_text()
    {
        var root = Run();

        var calledOff = root.GetProperty("fractionCalledOff").GetBoolean();
        var sent = Sent(root, "fractionSubmitted");

        Assert.True(calledOff);
        Assert.Equal(["change:1.5", "submit:form"], sent);
    }

    [Fact]
    public void A_date_half_typed_that_fired_no_input_is_still_sent_ahead_of_the_submit()
    {
        var root = Run();

        var sent = Sent(root, "aDateNobodyHeardTyped");

        Assert.Equal(["change:!date", "submit:form"], sent);
    }

    [Fact]
    public void Two_unread_fields_of_one_form_are_one_submit()
    {
        var root = Run();

        var submits = root.GetProperty("twoFieldsOneSubmit").GetInt32();

        Assert.Equal(1, submits);
    }

    [Fact]
    public void Beside_a_field_the_browser_refuses_for_its_own_reason_only_the_unread_field_is_sent()
    {
        var root = Run();

        var calledOff = root.GetProperty("besideRequiredCalledOff").GetBoolean();
        var leftToTheBrowser = root.GetProperty("requiredLeftToTheBrowser").GetBoolean();
        var sent = Sent(root, "besideRequired");
        var submits = root.GetProperty("besideRequiredSubmits").GetInt32();

        Assert.True(calledOff);
        Assert.True(leftToTheBrowser);
        Assert.Equal(["change:!number"], sent);
        Assert.Equal(0, submits);
    }

    [Fact]
    public void A_form_whose_handler_takes_what_was_posted_keeps_the_browsers_refusal_and_sends_nothing()
    {
        var root = Run();

        var calledOff = root.GetProperty("noModelCalledOff").GetBoolean();
        var submits = root.GetProperty("noModelSubmits").GetInt32();
        var sent = Sent(root, "noModelSent");

        Assert.False(calledOff);
        Assert.Equal(0, submits);
        Assert.Empty(sent);
    }

    [Fact]
    public void A_pattern_the_framework_wrote_from_the_fields_rule_is_submitted_for_the_page_to_refuse()
    {
        var root = Run();

        var calledOff = root.GetProperty("ownPatternCalledOff").GetBoolean();
        var sent = Sent(root, "ownPatternSubmitted");

        Assert.True(calledOff);
        Assert.Equal(["change:abc", "submit:form"], sent);
    }

    [Fact]
    public void A_step_the_framework_wrote_from_the_fields_rule_is_submitted_for_the_page_to_judge()
    {
        var root = Run();

        var calledOff = root.GetProperty("ownStepCalledOff").GetBoolean();
        var sent = Sent(root, "ownStepSubmitted");

        Assert.True(calledOff);
        Assert.Equal(["change:12.34", "submit:form"], sent);
    }

    [Fact]
    public void A_bound_and_a_least_length_the_framework_wrote_are_submitted_for_the_page_to_refuse()
    {
        var limits = Run().GetProperty("ownLimits").EnumerateArray().ToArray();

        Assert.Equal(3, limits.Length);
        Assert.All(limits, static limit => Assert.True(limit.GetProperty("calledOff").GetBoolean()));
        Assert.All(limits, static limit => Assert.Equal(1, limit.GetProperty("submits").GetInt32()));
    }

    [Fact]
    public void A_limit_the_app_wrote_stays_the_browsers_beside_one_the_framework_wrote()
    {
        var limits = Run().GetProperty("limitsOfTheApp").EnumerateArray().ToArray();

        Assert.Equal(4, limits.Length);
        Assert.All(limits, static limit => Assert.False(limit.GetProperty("calledOff").GetBoolean()));
        Assert.All(limits, static limit => Assert.Equal(0, limit.GetProperty("submits").GetInt32()));
    }

    [Fact]
    public void A_pattern_the_author_wrote_stays_the_browsers_to_refuse()
    {
        var root = Run();

        var calledOff = root.GetProperty("authorPatternCalledOff").GetBoolean();
        var submits = root.GetProperty("authorPatternSubmits").GetInt32();

        Assert.False(calledOff);
        Assert.Equal(0, submits);
    }

    [Fact]
    public void A_step_the_app_wrote_an_unbound_field_and_a_number_out_of_its_range_stay_the_browsers()
    {
        var root = Run();

        var calledOff = root.GetProperty("leftToTheBrowser").EnumerateArray().Select(value => value.GetBoolean()).ToArray();
        var submits = root.GetProperty("leftToTheBrowserSubmits").GetInt32();

        Assert.Equal([false, false, false], calledOff);
        Assert.Equal(0, submits);
    }
}
