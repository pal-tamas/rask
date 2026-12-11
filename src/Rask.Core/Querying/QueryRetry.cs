using Rask.Core.Messaging;
using Rask.Wire;

namespace Rask.Core.Querying;

/// <summary>When a failed read is worth another attempt, and how long to wait before it.</summary>
internal static class QueryRetry
{
    /// <summary>A refusal — not found, forbidden, a conflict — is the answer; another attempt would get it again.</summary>
    internal static bool IsWorthIt(Exception error) => error is not (OperationCanceledException or IFieldFailures or KeyNotFoundException) && Refusal.Find(error) is null;

    /// <summary>One second, then two: false when the wait was cancelled.</summary>
    internal static async Task<bool> Wait(int attempt, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)), cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
