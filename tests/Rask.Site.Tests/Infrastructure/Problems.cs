using Rask.Values;

namespace Rask.Site.Tests.Infrastructure;

// What a model's own rules say, all of them, in the order it says them: the way a test reads IRules.Rules().
internal static class Problems
{
    public static async Task<List<Problem>> Of(IRules model)
    {
        var problems = new List<Problem>();
        await foreach (var problem in model.Rules())
        {
            problems.Add(problem);
        }

        return problems;
    }
}
