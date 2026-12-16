using Rask.Values;

namespace Rask.Site.Features;

public sealed class AccountModel : IRules
{
    public string? FullName { get; set; }

    public string? Email { get; set; }

    public int? Age { get; set; }

    public string? Plan { get; set; }

    public string? Bio { get; set; }

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(FullName))
        {
            yield return Problem.At(FullName, "Full name is required.");
        }
        else if (FullName.Length is < 2 or > 60)
        {
            yield return Problem.At(FullName, "Full name must be 2–60 characters.");
        }

        if (string.IsNullOrWhiteSpace(Email))
        {
            yield return Problem.At(Email, "Email is required.");
        }
        else if (!EmailShape.Fits(Email))
        {
            yield return Problem.At(Email, "Enter a valid email address.");
        }

        if (Age is < 18 or > 120)
        {
            yield return Problem.At(Age, "Age must be between 18 and 120.");
        }

        if (string.IsNullOrEmpty(Plan))
        {
            yield return Problem.At(Plan, "Pick a plan.");
        }

        if (Bio is { Length: > 200 })
        {
            yield return Problem.At(Bio, "Bio must be 200 characters or fewer.");
        }
    }
}
