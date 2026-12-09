using System.Globalization;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Tests.Globalization;
using Rask.Values;
using Text = Rask.Values.Text;

#pragma warning disable RASK014 // the page and the input are rendered by hand, as the form tests render them

namespace Rask.Core.Tests.Values;

using static Rask.Core.Tests.Markup;

/// <summary>A driver's name, its length said once.</summary>
public sealed partial record FacetDriverName(string Value) : Text(Value, MaxLength: 10);

/// <summary>A quantity, its precision and scale said once.</summary>
public sealed partial record FacetQuantity(decimal Value) : Number(Value, Precision: 18, Scale: 4);

// A value object states its length, precision and scale once, and everything reads them from there: the column (proved in
// Rask.Providers.E2E.Tests' ValueObjectFacetColumnTests), the rule its Create/TryCreate/Check asks — in the reader's
// language — and the input a form binds to it.
[Collection(CultureCollection.Name)]
public sealed class DeclaredFacetsTests : IDisposable
{
    private static readonly CultureInfo Hungarian = CultureInfo.GetCultureInfo("hu-HU");

    static DeclaredFacetsTests() =>
        RaskValidation.RegisterFieldShapes(typeof(Delivery), static name => name switch
        {
            nameof(Delivery.Driver) => FacetDriverName.__Field,
            nameof(Delivery.Quantity) => FacetQuantity.__Field,
            _ => null,
        });

    public DeclaredFacetsTests() => RaskCulture.IsEnabled = true;

    public void Dispose() => RaskCulture.ResetForTests();

    [Fact]
    [RestoreCulture]
    public void A_text_longer_than_its_declared_length_is_refused_in_the_readers_language()
    {
        CultureInfo.CurrentUICulture = Hungarian;

        var checkedText = FacetDriverName.Check(new string('a', 11)).ToList();
        var made = FacetDriverName.TryCreate(new string('a', 11), out _, out var problems);

        Assert.Equal(["Maximum 10 karakter hosszúnak kell lennie."], checkedText);
        Assert.False(made);
        Assert.Equal("Maximum 10 karakter hosszúnak kell lennie.", Assert.Single(problems).Message);
    }

    [Fact]
    [RestoreCulture]
    public void A_number_with_more_decimals_than_its_declared_scale_is_refused_in_the_readers_language()
    {
        CultureInfo.CurrentUICulture = Hungarian;

        var checkedNumber = FacetQuantity.Check(1.23456m).ToList();
        var fits = FacetQuantity.Check(1.2345m).ToList();

        Assert.Equal(["Legfeljebb 4 tizedesjegy adható meg."], checkedNumber);
        Assert.Empty(fits);
    }

    [Fact]
    public void The_input_bound_to_it_takes_its_declared_length_and_the_step_its_scale_calls_for()
    {
        var delivery = new Delivery();

        var text = Page.Render(() => Input.Bind(() => delivery.Driver)).Render();
        var number = Page.Render(() => Input.Bind(() => delivery.Quantity)).Render();

        Assert.Contains("maxlength=\"10\"", text, StringComparison.Ordinal);
        Assert.Contains("step=\"0.0001\"", number, StringComparison.Ordinal);
    }

    private sealed class Delivery
    {
        public string? Driver { get; set; }

        public decimal? Quantity { get; set; }
    }
}
