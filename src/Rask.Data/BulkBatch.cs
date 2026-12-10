namespace Rask.Data;

/// <summary>How many rows one batch of <c>Import</c>, or one page of a <c>Where(…).ForEach(…)</c> walk, may hold.</summary>
internal static class BulkBatch
{
    /// <summary>The most rows one batch may hold.</summary>
    internal const int MaxSize = 10_000;

    /// <summary>Refuses a batch size outside 1 to <see cref="MaxSize" />.</summary>
    internal static void Check(int size, string parameter)
    {
        if (size is < 1 or > MaxSize)
        {
            throw new ArgumentOutOfRangeException(parameter, size, $"The batch size must be between 1 and {MaxSize}.");
        }
    }
}
