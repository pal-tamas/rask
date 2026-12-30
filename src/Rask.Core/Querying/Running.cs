namespace Rask.Core;

/// <summary>The command is running (<see cref="CommandState" />).</summary>
public sealed record Running
{
    internal static readonly Running Instance = new();
}
