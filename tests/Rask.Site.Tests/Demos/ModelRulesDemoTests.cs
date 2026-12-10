using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Demos;

using static Rask.Site.Markup;

/// <summary>
///     The forms guide's <c>IRules</c> demo: the model's own <c>Rules()</c> refuses a delivery that is not after its
///     pickup, with nothing written on the form, and a valid window ships.
/// </summary>
public sealed partial class ModelRulesDemoTests
{
    [Fact]
    public void The_demo_draws_the_pickup_and_delivery_pickers_and_the_ship_button()
    {
        var page = Page.Render(() => ModelRulesDemo, TestServices.Default());

        var html = page.Html;

        Assert.Contains("vmr-pickup", html, StringComparison.Ordinal);
        Assert.Contains("vmr-delivery", html, StringComparison.Ordinal);
        Assert.Contains(">Ship<", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_delivery_that_is_not_after_its_pickup_is_refused_by_the_models_own_rule()
    {
        var page = Page.Render(() => ModelRulesDemo, TestServices.Default());

        await page.On("form").Submit();

        page.Shows("Delivery must be after pickup.");
        Assert.DoesNotContain("Shipped:", page.Html, StringComparison.Ordinal);
    }
}
