namespace Rask.Core;

/// <summary>The first read is on its way: there is nothing to show yet (<see cref="QueryState{T}" />).</summary>
public sealed record Pending
{
    internal static readonly Pending Instance = new();
}
