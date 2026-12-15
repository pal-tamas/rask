using Rask.Values;

namespace Rask.Site.Features;

public sealed class TodoForm : IRules
{
    public string Title { get; set; } = "";

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            yield return Problem.At(Title, "Title is required.");
        }
        else if (Title.Length > 120)
        {
            yield return Problem.At(Title, "Title must be 1–120 characters.");
        }
    }
}
