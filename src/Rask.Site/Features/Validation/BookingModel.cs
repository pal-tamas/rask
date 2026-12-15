using Rask.Values;

namespace Rask.Site.Features;

public sealed class BookingModel : IRules
{
    private static readonly DateOnly Today = new(2026, 5, 14);

    public string Name { get; set; } = "";

    public DateOnly Departure { get; set; } = new(2026, 7, 1);

    public DateOnly Arrival { get; set; } = new(2026, 7, 5);

    // Every problem at once: one under the field it is about, one about the booking as a whole.
    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            yield return Problem.At(Name, "Name is required.");
        }

        if (Departure < Today)
        {
            yield return Problem.At(Departure, "Departure cannot be in the past.");
        }

        if (Arrival <= Departure)
        {
            yield return Problem.Whole("Arrival must be after departure.");
        }
    }
}
