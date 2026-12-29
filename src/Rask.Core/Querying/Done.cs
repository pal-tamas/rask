namespace Rask.Core;

/// <summary>The command's last run succeeded (<see cref="CommandState" />).</summary>
public sealed record Done
{
    internal static readonly Done Instance = new();
}
