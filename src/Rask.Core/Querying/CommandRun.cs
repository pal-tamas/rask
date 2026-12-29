namespace Rask.Core.Querying;

/// <summary>One run of a command, for one argument.</summary>
internal abstract class CommandRun
{
    /// <summary>The case the command is in once it has ended (<see cref="CommandRuns.State" />).</summary>
    internal object Outcome { get; set; } = Idle.Instance;
}
