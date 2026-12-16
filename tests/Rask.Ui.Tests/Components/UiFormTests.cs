using Rask.Testing;

namespace Rask.UiTests.Components;

/// <summary>
///     <c>Ui.Form.OnSubmit(() =&gt; …)</c>: a plain form over the component that draws it, its fields the component's own
///     members — a number left unset shown empty and refused as required, and the entry's refusals said under the field
///     bound to the member they name.
/// </summary>
public sealed class UiFormTests
{
    [Fact]
    public async Task A_number_left_unset_shows_empty_and_a_submit_is_refused_as_required_under_it()
    {
        var form = new ChargeForm();
        var page = Rendered.Render(form);

        var shown = page.Find("#amount").Attribute("value");
        await page.On("form").Submit();

        Assert.True(string.IsNullOrEmpty(shown));
        Assert.Contains(Rules.Required, page.TextOf("#amount-error"), StringComparison.Ordinal);
        Assert.Equal(0, form.Submits);
    }

    [Fact]
    public async Task A_number_the_reader_typed_reaches_the_submit_as_its_member()
    {
        var form = new ChargeForm();
        var page = Rendered.Render(form);

        await page.On("#amount").Change("12.5");
        await page.On("form").Submit();

        Assert.Equal(1, form.Submits);
        Assert.Equal(12.5m, form.Sent);
    }

    [Fact]
    public async Task A_zero_the_reader_typed_is_a_value_and_not_left_unset()
    {
        var form = new ChargeForm();
        var page = Rendered.Render(form);

        await page.On("#amount").Change("0");
        await page.On("form").Submit();

        Assert.Equal(1, form.Submits);
        Assert.Equal(0m, form.Sent);
    }

    [Fact]
    public async Task A_value_set_from_code_before_the_render_shows_and_is_submitted()
    {
        var form = new ChargeForm();
        form.Load(900);
        var page = Rendered.Render(form);

        var shown = page.Find("#amount").Attribute("value");
        await page.On("form").Submit();

        Assert.Equal("900", shown);
        Assert.Equal(900m, form.Sent);
    }

    [Fact]
    public async Task A_refusal_naming_a_parameter_is_said_under_the_field_bound_to_the_member_of_that_name()
    {
        var form = new ChargeForm { Thrown = new TestRefusal("Too much.", "amount") };
        form.Load(900);
        var page = Rendered.Render(form);

        await page.On("form").Submit();

        Assert.Equal(1, form.Submits);
        Assert.Contains("Too much.", page.TextOf("#amount-error"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_naming_a_row_is_said_under_that_rows_field()
    {
        var form = new ChargeForm { Thrown = new TestRefusal("Not that many.", "Lines[1].Quantity") };
        form.Load(10, new Line { Quantity = 1 }, new Line { Quantity = 99 });
        var page = Rendered.Render(form);

        await page.On("form").Submit();

        Assert.Equal("", page.TextOf("#line-0-error"));
        Assert.Contains("Not that many.", page.TextOf("#line-1-error"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_naming_no_bound_member_is_said_at_the_form()
    {
        var form = new ChargeForm { Thrown = new TestRefusal("Closed for the day.", "Till") };
        form.Load(10);
        var page = Rendered.Render(form);

        await page.On("form").Submit();

        Assert.Equal("", page.TextOf("#amount-error"));
        Assert.Contains("Closed for the day.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_private_property_binds_as_a_field_does()
    {
        var form = new NoteForm();
        var page = Rendered.Render(form);

        await page.On("#title").Change("Groceries");
        await page.On("form").Submit();

        Assert.Equal("Groceries", form.Sent);
    }

    [Fact]
    public async Task A_day_value_object_field_bound_to_a_date_picker_is_required_and_refused_empty_on_submit()
    {
        var form = new DueForm();
        var page = Rendered.Render(form);

        var required = page.Exists("#due[aria-required=\"true\"]");
        await page.On("form").Submit();

        Assert.True(required);
        Assert.Contains(Rules.Required, page.TextOf("#due-error"), StringComparison.Ordinal);
        Assert.Equal(0, form.Submits);
    }

    [Fact]
    public void A_wide_flyout_takes_the_width_a_form_with_rows_needs_and_a_plain_one_keeps_fluxs()
    {
        var wide = Rendered.Render(() => Ui.Dialog.Flyout().Wide().Open(true)["Rows"]);
        var plain = Rendered.Render(() => Ui.Dialog.Flyout().Open(true)["Fields"]);

        var (wideDialog, plainDialog) = (wide.Find("dialog").Attribute("class"), plain.Find("dialog").Attribute("class"));

        Assert.Contains("md:w-[min(84rem,100vw)]", wideDialog, StringComparison.Ordinal);
        Assert.DoesNotContain("84rem", plainDialog, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ui_form_asks_before_it_is_left_unless_it_says_it_does_not()
    {
        var asking = Rendered.Render(new GuardedCharge(true));
        var silent = Rendered.Render(new GuardedCharge(false));

        var question = asking.Find("form").Attribute("data-rask-confirm-leave");
        var none = silent.Find("form").Attribute("data-rask-confirm-leave");

        Assert.Equal("Leave without saving?", question);
        Assert.Null(none);
    }

    private sealed class Line
    {
        public decimal? Quantity { get; set; }
    }

    private sealed class GuardedCharge(bool asks) : Rask.Core.Component
    {
        private decimal _amount;

        protected override Rask.Core.Component? Render() =>
            asks
                ? Ui.Form.OnSubmit(() => Task.CompletedTask)[Ui.Input.Bind(() => _amount).Id("amount")]
                : Ui.Form.OnSubmit(() => Task.CompletedTask).ConfirmLeave(null)[Ui.Input.Bind(() => _amount).Id("amount")];
    }

    private sealed class ChargeForm : Rask.Core.Component
    {
        private decimal Amount;
        private List<Line> Lines = [];

        internal Exception? Thrown { get; init; }

        internal int Submits { get; private set; }

        internal decimal? Sent { get; private set; }

        internal void Load(decimal amount, params Line[] lines) => (Amount, Lines) = (amount, [.. lines]);

        protected override Rask.Core.Component? Render() =>
            Ui.Form.OnSubmit(() => Charge(Amount))[
                Ui.Input.Bind(() => Amount).Label("Amount").Id("amount"),
                Lines.Select((line, at) => Ui.Input.Key(line).Bind(() => line.Quantity).Label("Quantity").Id($"line-{at}")),
                Ui.Button.Submit["Save"]
            ];

        // What an entry is to the form: called with the members, refusing with what it throws.
        private Task Charge(decimal amount)
        {
            Submits++;
            Sent = amount;
            return Thrown is null ? Task.CompletedTask : Task.FromException(Thrown);
        }
    }

    private sealed class DueForm : Rask.Core.Component
    {
        private InvoiceDay Due = null!;

        internal int Submits { get; private set; }

        protected override Rask.Core.Component? Render() =>
            Ui.Form.OnSubmit(() => Submits++)[
                Ui.DatePicker.Bind(() => Due).Type(Ui.DatePickerType.Button).Locale("en-US").On(new DateOnly(2026, 10, 9)).Label("Due").Id("due"),
                Ui.Button.Submit["Save"]
            ];
    }

    private sealed class NoteForm : Rask.Core.Component
    {
        private string? Title { get; set; }

        internal string? Sent { get; private set; }

        protected override Rask.Core.Component? Render() =>
            Ui.Form.OnSubmit(() => Sent = Title)[Ui.Input.Bind(() => Title).Id("title"), Ui.Button.Submit["Save"]];
    }
}
