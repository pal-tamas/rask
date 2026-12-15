using Rask.Values;

namespace Rask.Site.Features;

public sealed class SignupModel : IRules
{
    public string Username { get; set; } = "";

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(Username))
        {
            yield return Problem.At(Username, "Username is required.");
        }
        else if (Username.Length is < 3 or > 20)
        {
            yield return Problem.At(Username, "Username must be 3–20 characters.");
        }
    }
}
