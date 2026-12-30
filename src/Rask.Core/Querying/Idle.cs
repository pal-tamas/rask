namespace Rask.Core;

/// <summary>The command has not run, was reset, or its last run was called off (<see cref="CommandState" />).</summary>
public sealed record Idle
{
    internal static readonly Idle Instance = new();
}
