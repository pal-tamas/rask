namespace Rask.Core;

/// <summary>The read failed, and there are no rows from before to show (<see cref="QueryState{T}" />).</summary>
/// <param name="Error">What it threw. Its message is written for the log, not for the reader.</param>
public sealed record Failed(Exception Error);
