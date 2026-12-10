using Rask.Values;

namespace Rask.Site.Features;

// A form's own model with a rule across its fields: IRules, written as an aggregate writes Rules(). The same rule is
// asked by a form over it, by a command that carries it, and by a minimal API or a controller that binds it.
public sealed class ShippingWindow : IRules
{
    public DateOnly Pickup { get; set; } = new(2026, 6, 1);
    public DateOnly Delivery { get; set; } = new(2026, 6, 1);

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (Delivery <= Pickup)
        {
            yield return Problem.At(Delivery, "Delivery must be after pickup.");
        }
    }
}
