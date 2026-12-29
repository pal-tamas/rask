namespace Rask.Core;

/// <summary>The query has rows to show (<see cref="QueryState{T}" />).</summary>
/// <typeparam name="T">What the query reads.</typeparam>
/// <param name="Data">What was read.</param>
public sealed record Loaded<T>(T Data)
{
    /// <summary>Whether these are the rows before, standing in while the ones for the new values are read.</summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>What the last read threw, when it failed and these rows are the ones from before it; null otherwise.</summary>
    public Exception? Error { get; init; }
}
