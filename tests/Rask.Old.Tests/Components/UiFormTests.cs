using Rask.Core.Forms;
using Rask.Testing;

namespace Rask.OldTests.Components;

/// <summary>
///     <c>Ui.Form.Model(request)</c>: a form over the request a component holds, its submit a visible call — a number left unset shown
///     empty and refused as required, and the entry's refusals said under the field bound to the member they name.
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
    public async Task A_refusal_naming_a_parameter_is_said_under_the_field_bound_to_the_member_of_that_name()
    {
        var form = new ChargeForm { Thrown = new TestRefusal("Too much.", "amount") };
        form.R.Amount = 900;
        var page = Rendered.Render(form);

        await page.On("form").Submit();

        Assert.Equal(1, form.Submits);
        Assert.Contains("Too much.", page.TextOf("#amount-error"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_naming_a_row_is_said_under_that_rows_field()
    {
        var form = new ChargeForm { Thrown = new TestRefusal("Not that many.", "Lines[1].Quantity") };
        form.R.Amount = 10;
        form.R.Lines.AddRange([new() { Quantity = 1 }, new() { Quantity = 99 }]);
        var page = Rendered.Render(form);

        await page.On("form").Submit();

        Assert.Equal("", page.TextOf("#line-0-error"));
        Assert.Contains("Not that many.", page.TextOf("#line-1-error"), StringComparison.Ordinal);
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

    // What an entry's generated request is to a form: a number held empty until it is set, and rows of its own.
    private sealed class Charge : IUnsetMembers
    {
        private decimal? _amount;

        public decimal Amount { get => _amount ?? default; set => _amount = value; }

        public List<Line> Lines { get; } = [];

        bool IUnsetMembers.IsUnset(string member) => member == nameof(Amount) && _amount is null;
    }

    private sealed class Line
    {
        public decimal? Quantity { get; set; }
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

    private sealed class GuardedCharge(bool asks) : Rask.Core.Component
    {
        private readonly Charge _r = new();

        protected override Rask.Core.Component? Render() =>
            Ui.Form.Model(_r).OnSubmit(() => Task.CompletedTask).ConfirmLeave(asks)[r => [Ui.Input.Bind(() => r.Amount).Id("amount")]];
    }

    private sealed class ChargeForm : Rask.Core.Component
    {
        internal Charge R { get; } = new();

        internal Exception? Thrown { get; init; }

        internal int Submits { get; private set; }

        protected override Rask.Core.Component? Render() =>
            Ui.Form.Model(R).OnSubmit(Save)[r => [
                Ui.Input.Bind(() => r.Amount).Label("Amount").Id("amount"),
                .. r.Lines.Select((line, at) => Ui.Input.Key(line).Bind(() => line.Quantity).Label("Quantity").Id($"line-{at}")),
                Ui.Button.Submit["Save"]
            ]];

        private Task Save()
        {
            Submits++;
            return Thrown is null ? Task.CompletedTask : Task.FromException(Thrown);
        }
    }
}
