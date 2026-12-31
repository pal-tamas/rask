using System.Globalization;
using Rask.Values;

namespace Rask.Site.Features.UiDocs.Examples;

// A day and a time the model keeps apart: each part binds its own member and says its own message under itself.
public sealed partial class DayAndTimePartsExample : Component
{
    private readonly Slot _slot = new();
    private string _said = "Nothing saved yet.";

    protected override Component? Render() =>
        Div.Class("space-y-3")[
            Form.Model(_slot).OnSubmit(Save).ConfirmLeave(false).Id("udt-parts-form").Class("max-w-md space-y-6")[
                Ui.DayAndTime.Bind(() => _slot.Day, () => _slot.Time).Label("Delivered").Id("udt-parts").AriaRequired(() => true),
                Ui.Button.Type(Ui.ButtonType.Submit).Primary["Save"]
            ],
            Ui.Text.Id("udt-parts-said")[_said]
        ];

    private void Save(Slot slot) =>
        _said = "Saved " + slot.Day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + " at " + slot.Time?.ToString("HH:mm", CultureInfo.InvariantCulture) + ".";

    // Both parts are required, and nothing is delivered on a Sunday: the model's own rules, each under the part it is about.
    public sealed class Slot : IRules
    {
        public DateOnly? Day { get; set; }

        public TimeOnly? Time { get; set; }

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (Day is null)
            {
                yield return Problem.At(Day, "The Day field is required.");
            }
            else if (Day.Value.DayOfWeek == DayOfWeek.Sunday)
            {
                yield return Problem.At(Day, "Nothing is delivered on a Sunday.");
            }

            if (Time is null)
            {
                yield return Problem.At(Time, "The Time field is required.");
            }
        }
    }
}
