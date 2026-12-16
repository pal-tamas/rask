using Rask.Values;

namespace Rask.Site.Features;

public sealed class TaskModel : IRules
{
    public string Title { get; set; } = "";

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            yield return Problem.At(Title, "Title is required.");
        }
    }
}
