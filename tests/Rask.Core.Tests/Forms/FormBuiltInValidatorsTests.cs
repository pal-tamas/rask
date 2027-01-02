using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

// What a form registers by itself: the model's own Rules() where it has some, and nothing over a plain model — no
// attribute pass, no discovered validator, so a form over a plain model stays synchronous.
public sealed class FormBuiltInValidatorsTests
{
    [Fact]
    public void A_form_over_a_plain_model_registers_no_validator_and_stays_synchronous()
    {
        var model = new Plain();
        EditContext? form = null;

        Rendered.Render(() => Form.Model(model)[Input.Bind(() => model.Name), Test.EditContextProbe(c => form = c)]);

        Assert.False(form!.HasAsyncValidator(typeof(RulesFieldValidator)));
        Assert.False(form.HasAsyncValidator(typeof(StoreRuleValidator)));
        Assert.False(form.HasAsyncValidators);
    }

    [Fact]
    public void A_form_over_a_model_with_rules_of_its_own_registers_them_once_however_often_it_renders()
    {
        var model = new Ruled();
        EditContext? form = null;
        var page = Rendered.Render(() => Form.Model(model)[Input.Bind(() => model.Name), Test.EditContextProbe(c => form = c)]);

        page.Render();
        page.Render();

        Assert.True(form!.HasAsyncValidator(typeof(RulesFieldValidator)));
        Assert.False(form.HasAsyncValidator(typeof(StoreRuleValidator)));
    }

    [Fact]
    public async Task A_plain_model_submits_with_no_rule_asked_of_it()
    {
        var model = new Plain();
        var saved = 0;
        var page = Rendered.Render(() => Form.Model(model).OnSubmit(_ => saved++)[Input.Bind(() => model.Name)]);

        await page.On("form").Submit();

        Assert.Equal(1, saved);
    }

    private sealed class Plain
    {
        public string? Name { get; set; }
    }

    private sealed class Ruled : IRules
    {
        public string? Name { get; set; }

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (Name is null)
            {
                yield return Problem.At(Name, "Say a name.");
            }
        }
    }
}
