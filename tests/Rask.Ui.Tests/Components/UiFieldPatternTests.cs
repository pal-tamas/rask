using Rask.Core.Forms;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary><c>Ui.Input</c> bound to a member whose shape has a pattern says it as the input's <c>pattern</c>.</summary>
public partial class UiFieldPatternTests
{
    // What a value object declared Text(Value, Pattern: …) registers for the member that holds it.
    static UiFieldPatternTests() =>
        RaskValidation.RegisterFieldShapes(typeof(Vehicle), static name => name == nameof(Vehicle.Plate)
            ? new FieldShape(FieldKind.Text) { Pattern = @"^[A-Z]{3}\d{3}$" }
            : null);

    [Fact]
    public void A_bound_input_says_the_pattern_its_field_must_match()
    {
        var vehicle = new Vehicle();

        var html = Ui.Input.Bind(() => vehicle.Plate).Label("Plate").ToHtml();

        Assert.Contains("pattern=\"[A-Z]{3}\\p{Nd}{3}\"", html, StringComparison.Ordinal);
        Assert.Contains(" data-rask-pattern", html, StringComparison.Ordinal);
    }

    private sealed class Vehicle
    {
        public string? Plate { get; set; }
    }
}
