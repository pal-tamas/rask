namespace Rask.Core;

/// <summary>The first read is on its way: there is nothing to show yet (<see cref="QueryState{T}" />).</summary>
public sealed record Loading
{
    internal static readonly Loading Instance = new();
}
