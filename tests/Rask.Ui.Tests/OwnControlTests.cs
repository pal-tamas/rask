using System.Globalization;
using System.Linq.Expressions;
using Rask.Testing;

namespace UiTests;

/// <summary>What a parcel costs and when it goes.</summary>
public sealed class Fee
{
    public decimal? Price { get; set; }
    public decimal Weight { get; set; }
    public DateOnly? Day { get; set; }
    public string Note { get; set; } = "";
}

/// <summary>An app's own control for a sum, over a member that may be empty.</summary>
public sealed partial class SumField : Component, IFormControl<decimal?>
{
    public Expression<Func<decimal?>>? Bind { get; set; }
    public Validator<decimal?>? Validate { get; set; }
    public Callback<decimal?> AfterBind { get; set; }
    public decimal? Value { get; set; }
    public Callback<decimal?> OnChange { get; set; }
    public string? Class { get; set; }
    public string Unit { get; set; } = "Ft";

    protected override Component? Render() =>
        Div.Class("sum", Class)[Input.Bind(Bind!).Id(FieldScope.Here?.ControlId).AriaDescribedBy(FieldScope.Here?.DescribedBy), Span[Unit]];
}

/// <summary>An app's own control over any member.</summary>
public sealed partial class AnyField<T> : Component, IFormControl<T>
{
    public Expression<Func<T>>? Bind { get; set; }
    public Validator<T>? Validate { get; set; }
    public Callback<T> AfterBind { get; set; }
    public T? Value { get; set; }
    public Callback<T> OnChange { get; set; }
    public string? Hint { get; set; }

    protected override Component? Render() => Div.Class("any")[Input.Bind(Bind!).Id(FieldScope.Here?.ControlId), Small[$"{Hint} {typeof(T).Name}"]];
}

/// <summary>An app's own control stands in a field as the kit's do: <c>Ui.Field.Bind(() =&gt; fee.Price)[SumField]</c>, with the field's member and no Bind of its own.</summary>
public sealed partial class OwnControlTests : ComponentTest
{
    private readonly Fee _fee = new() { Price = 1500, Weight = 2.5m };

    [Fact]
    public async Task It_shows_the_fields_member_and_writes_it()
    {
        var page = Render(() => Ui.Field.Bind(() => _fee.Price)[SumField]);

        Assert.Equal("1500", page.Find("input").Attribute("value"));
        Assert.Equal(page.Find("label").Attribute("for"), page.Find("input").Attribute("id"));
        await page.On("input").Change("1700");

        Assert.Equal(1700, _fee.Price);
    }

    [Fact]
    public void Its_own_steps_come_before_there_is_a_Bind()
    {
        var inField = Render(() => Ui.Field.Bind(() => _fee.Price)[SumField.Class("w-40").Unit("EUR")]);
        var alone = Render(() => SumField.Class("w-40").Unit("EUR").Bind(() => _fee.Price));

        Assert.Contains("<div class=\"sum w-40\">", inField.Html, StringComparison.Ordinal);
        Assert.Contains("<span>EUR</span>", inField.Html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"sum w-40\">", alone.Html, StringComparison.Ordinal);
        Assert.Contains("<span>EUR</span>", alone.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_that_is_never_empty_takes_the_control_of_one_that_may_be()
    {
        var page = Render(() => Ui.Field.Bind(() => _fee.Weight)[SumField]);

        await page.On("input").Change("3");

        Assert.Equal(3, _fee.Weight);
    }

    [Fact]
    public async Task One_over_any_type_takes_the_members()
    {
        var page = Render(() => Div[Ui.Field.Bind(() => _fee.Day)[AnyField], Ui.Field.Bind(() => _fee.Note)[AnyField.Hint("h")]]);

        await page.On("#f-note").Change("late");

        Assert.Equal("late", _fee.Note);
        Assert.Equal([" " + typeof(DateOnly?).Name, "h String"], page.FindAll("small").Select(static s => s.Text));
    }

    [Fact]
    public void What_is_written_beside_it_stands_and_a_condition_picks_it()
    {
        var foreign = true;

        var page = Render(() => Ui.Field.Bind(() => _fee.Price)[Ui.FieldLabel["What it costs"], foreign ? SumField.Unit("EUR") : SumField]);

        Assert.Contains("What it costs</label>", page.Html, StringComparison.Ordinal);
        Assert.Contains("<span>EUR</span>", page.Html, StringComparison.Ordinal);
    }

    // The build says both first; these are what is said of a chain it can't follow.
    [Fact]
    public void One_that_holds_another_type_and_one_in_no_field_say_so()
    {
#pragma warning disable RASK391, RASK392
        var another = Assert.ThrowsAny<Exception>(() => Render(() => Ui.Field.Bind(() => _fee.Note)[SumField]));
        var alone = Assert.ThrowsAny<Exception>(() => Render(() => Div[SumField]));
#pragma warning restore RASK391, RASK392

        Assert.Contains("SumField is a control for Decimal?, and the field's member Note is String.", another.ToString(), StringComparison.Ordinal);
        Assert.Contains("neither a Bind nor a Value", alone.ToString(), StringComparison.Ordinal);
    }
}
