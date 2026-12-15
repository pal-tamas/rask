using Rask.Testing;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>
///     A step that refuses with <c>UnprocessableContent.When(cond, () =&gt; field, sentence)</c> is told under the input
///     bound to that field, as a rule's message is.
/// </summary>
public sealed class UiRefusedWhenTests
{
    private const string Taken = "That name is taken.";

    [Fact]
    public async Task A_field_refused_with_When_is_told_under_the_input_bound_to_that_field()
    {
        var trip = new Trip();
        var page = Page.Render(() => Booking(trip));

        await page.On("form").Submit();

        Assert.Contains(Taken, page.TextOf("#trip-name-error"), StringComparison.Ordinal);
        Assert.Single(page.FindAll("[aria-invalid=\"true\"]"));
    }

    // The submit runs the step with what was typed; the step names its parameter, which the form calls `Name`.
    private static Rask.Core.Component Booking(Trip trip) =>
        Form.Model(trip).OnSubmit(_ =>
        {
            Rename(trip.Name);
            return Task.CompletedTask;
        })[
            Ui.Input.Bind(() => trip.Name).Label("Name").Id("trip-name"),
            Ui.Field[
                Ui.Label["Notes"],
                Ui.Textarea.Bind(() => trip.Notes).Id("trip-notes"),
                Ui.Error
            ],
            Ui.Button.Submit["Book"]
        ];

    private static void Rename(string name) => UnprocessableContent.When(name == "Ada", () => name, Taken);

    private sealed class Trip
    {
        public string Name { get; set; } = "Ada";
        public string Notes { get; set; } = "";
    }
}
