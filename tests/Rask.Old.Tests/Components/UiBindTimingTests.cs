using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     When the kit's input and textarea speak: at the next action unless they say otherwise (Flux's
///     <c>wire:model</c>), and <c>.Live()</c>, <c>.Debounce(…)</c> and <c>.Blur()</c> — <c>wire:model.live</c>,
///     <c>wire:model.live.debounce</c> and <c>wire:model.blur</c> — reach the element Core draws, with the rules
///     written beside them.
/// </summary>
public partial class UiBindTimingTests
{
    private sealed class Trip
    {
        public string Name { get; set; } = "";

        public string Notes { get; set; } = "";
    }

    private static IEnumerable<string> AtLeastThree(string value) =>
        value.Length < 3 ? ["Name is too short."] : [];

    [Fact]
    public void A_debounced_input_carries_its_pause_to_the_element()
    {
        var m = new Trip();

        var page = Rendered.Render(() => Form.Model(m)[
            Ui.Input.Bind(() => m.Name).Label("Name").Debounce(300.Milliseconds)
        ]);

        Assert.Equal("300", page.Find("input").Attribute("data-rask-debounce"));
        Assert.NotNull(page.Find("input").Attribute("data-rask-on-input"));
        Assert.Null(page.Find("input").Attribute("data-rask-on-change"));
    }

    [Fact]
    public void A_blur_bound_input_carries_its_mark_to_the_element()
    {
        var m = new Trip();

        var page = Rendered.Render(() => Form.Model(m)[Ui.Input.Bind(() => m.Name).Label("Name").Blur()]);

        Assert.Equal("blur", page.Find("input").Attribute("data-rask-bind-on"));
        Assert.Null(page.Find("input").Attribute("data-rask-on-input"));
    }

    [Fact]
    public void An_input_and_a_textarea_with_no_step_wait_for_the_next_action()
    {
        var m = new Trip();

        var input = Rendered.Render(() => Form.Model(m)[Ui.Input.Bind(() => m.Name).Label("Name")]).Find("input");
        var textarea = Rendered.Render(() => Form.Model(m)[Ui.Textarea.Bind(() => m.Notes)]).Find("textarea");

        Assert.All([input, textarea], field =>
        {
            Assert.NotNull(field.Attribute("data-rask-on-change"));
            Assert.Equal("action", field.Attribute("data-rask-bind-on"));
            Assert.Null(field.Attribute("data-rask-on-input"));
            Assert.Null(field.Attribute("data-rask-debounce"));
        });
    }

    [Fact]
    public void A_live_input_and_a_live_textarea_are_sent_as_they_are_typed_after_150_milliseconds()
    {
        var m = new Trip();

        var input = Rendered.Render(() => Form.Model(m)[Ui.Input.Bind(() => m.Name).Label("Name").Live()]).Find("input");
        var textarea = Rendered.Render(() => Form.Model(m)[Ui.Textarea.Bind(() => m.Notes).Live()]).Find("textarea");

        Assert.All([input, textarea], field =>
        {
            Assert.NotNull(field.Attribute("data-rask-on-input"));
            Assert.Equal("150", field.Attribute("data-rask-debounce"));
            Assert.Null(field.Attribute("data-rask-on-change"));
            Assert.Null(field.Attribute("data-rask-bind-on"));
        });
    }

    [Fact]
    public void A_live_field_that_names_its_own_pause_carries_that_pause()
    {
        var m = new Trip();

        var input = Rendered.Render(() => Form.Model(m)[
            Ui.Input.Bind(() => m.Name).Label("Name").Live().Debounce(300.Milliseconds)
        ]).Find("input");
        var textarea = Rendered.Render(() => Form.Model(m)[
            Ui.Textarea.Bind(() => m.Notes).Live().Debounce(300.Milliseconds)
        ]).Find("textarea");

        Assert.Equal("300", input.Attribute("data-rask-debounce"));
        Assert.Equal("300", textarea.Attribute("data-rask-debounce"));
    }

    [Fact]
    public void A_pause_of_zero_sends_every_keystroke_of_an_input_and_a_textarea()
    {
        var m = new Trip();

        var input = Rendered.Render(() => Form.Model(m)[
            Ui.Input.Bind(() => m.Name).Label("Name").Debounce(TimeSpan.Zero)
        ]).Find("input");
        var textarea = Rendered.Render(() => Form.Model(m)[
            Ui.Textarea.Bind(() => m.Notes).Debounce(TimeSpan.Zero)
        ]).Find("textarea");

        Assert.All([input, textarea], field =>
        {
            Assert.NotNull(field.Attribute("data-rask-on-input"));
            Assert.Null(field.Attribute("data-rask-debounce"));
            Assert.Null(field.Attribute("data-rask-bind-on"));
        });
    }

    [Fact]
    public void A_textarea_carries_both_steps_to_the_element()
    {
        var m = new Trip();

        var debounced = Rendered.Render(() => Form.Model(m)[Ui.Textarea.Bind(() => m.Notes).Debounce(500.Milliseconds)]);
        var blurred = Rendered.Render(() => Form.Model(m)[Ui.Textarea.Bind(() => m.Notes).Blur()]);

        Assert.Equal("500", debounced.Find("textarea").Attribute("data-rask-debounce"));
        Assert.Equal("blur", blurred.Find("textarea").Attribute("data-rask-bind-on"));
    }

    [Fact]
    public async Task A_blur_bound_inputs_message_shows_under_it_in_the_one_message_leaving_sends()
    {
        var m = new Trip();
        var page = Rendered.Render(() => Form.Model(m)[
            Ui.Input.Bind(() => m.Name).Label("Name").Blur().Validate(AtLeastThree)
        ]);

        await page.On("input").Change("At");

        page.Shows("Name is too short.");
        Assert.NotNull(page.Find("input").Attribute("data-rask-on-edit"));
    }

    [Fact]
    public async Task The_first_edit_takes_the_message_from_under_the_input()
    {
        var m = new Trip();
        var page = Rendered.Render(() => Form.Model(m)[
            Ui.Input.Bind(() => m.Name).Label("Name").Debounce(300.Milliseconds).Validate(AtLeastThree)
        ]);
        await page.On("input").Input("At");

        await page.On("input").Raise("edit");

        page.DoesNotShow("Name is too short.");
        Assert.Null(page.Find("input").Attribute("data-rask-on-edit"));
    }

    [Fact]
    public async Task A_masked_input_that_waits_still_lays_the_value_into_its_pattern()
    {
        var m = new Trip();
        var page = Rendered.Render(() => Form.Model(m)[
            Ui.Input.Bind(() => m.Name).Label("Phone").Mask("(999) 999-9999").Debounce(300.Milliseconds)
        ]);

        await page.On("input").Input("5551234567");

        Assert.Equal("(555) 123-4567", m.Name);
        Assert.Equal("(999) 999-9999", page.Find("input").Attribute("data-rask-mask"));
    }

    [Fact]
    public async Task Two_rules_on_a_kit_input_run_in_order_and_stop_at_the_first_that_rejects()
    {
        var m = new Trip();
        var looked = new List<string>();
        var page = Rendered.Render(() => Form.Model(m)[
            Ui.Input.Bind(() => m.Name).Label("Name").Debounce(300.Milliseconds)
                .Validate(AtLeastThree)
                .Validate(async v =>
                {
                    await Task.Yield();
                    looked.Add(v);
                    return v == "Atlantis" ? ["Name is taken."] : [];
                })
        ]);

        await page.On("input").Input("At");
        await page.On("input").Input("Atlantis");

        Assert.Equal(["Atlantis"], looked);
        page.Shows("Name is taken.");
    }
}
