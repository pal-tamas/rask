using Rask.Testing;

namespace UiTests;

public sealed class RequiredPeriods
{
    public Rask.Values.DateRange Period { get; set; } = null!;

    public Rask.Values.DateRange? Optional { get; set; }
}

/// <summary>A period in a member that may not be empty is one that must be filled: left empty, the field refuses it.</summary>
public sealed partial class RequiredPeriodTests : ComponentTest
{
    [Fact]
    public async Task A_period_in_a_member_that_may_not_be_empty_is_refused_when_left_empty_and_an_optional_one_is_not()
    {
        var model = new RequiredPeriods();
        var saved = 0;
        var page = Render(() => Form.Model(model).OnSubmit(() => saved++)[Ui.Field.Bind(() => model.Period)[Ui.Calendar.NumberOfMonths(2)], Ui.Button.Submit["Save"]]);
        var optional = Render(() => Form.Model(model).OnSubmit(() => saved += 10)[Ui.Field.Bind(() => model.Optional)[Ui.Calendar.NumberOfMonths(2)], Ui.Button.Submit["Save"]]);

        await page.On("form").Submit();
        await optional.On("form").Submit();

        Assert.Single(page.FindAll("[data-slot=\"field-error\"]"));
        Assert.Equal(10, saved);
    }
}
