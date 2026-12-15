using Rask.Values;

namespace Rask.Site.Features;

// The rules live on the model: its Rules() names each problem under the member it is about, and a form over it shows
// each message under that field as it is committed and on submit.
public sealed class RegistrationModel : IRules
{
    public string Name { get; set; } = "";

    public string Email { get; set; } = "";

    public int Age { get; set; }

    // Nullable so "nothing picked yet" is null, which is what selects a select's placeholder. An empty string
    // matches no option, so the browser would show the first plan as chosen while the model held none.
    public string? Plan { get; set; }

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            yield return Problem.At(Name, "Name is required.");
        }
        else if (Name.Length is < 2 or > 40)
        {
            yield return Problem.At(Name, "Name must be 2–40 characters.");
        }

        if (string.IsNullOrWhiteSpace(Email))
        {
            yield return Problem.At(Email, "Email is required.");
        }
        else if (!EmailShape.Fits(Email))
        {
            yield return Problem.At(Email, "Enter a valid email address.");
        }

        if (Age is < 13 or > 120)
        {
            yield return Problem.At(Age, "Age must be between 13 and 120.");
        }

        if (string.IsNullOrEmpty(Plan))
        {
            yield return Problem.At(Plan, "Pick a plan.");
        }
    }
}
