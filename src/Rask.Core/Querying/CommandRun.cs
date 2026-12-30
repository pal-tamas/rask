namespace Rask.Core.Querying;

/// <summary>One run of a command, for one argument.</summary>
internal abstract class CommandRun
{
    private static readonly AsyncLocal<CommandRun?> Around = new();

    private CommandRun? _within;

    /// <summary>The case the command is in once it has ended (<see cref="CommandRuns.State" />).</summary>
    internal object Outcome { get; set; } = Idle.Instance;

    /// <summary>Makes this the run whatever it calls is part of, until the calling method returns.</summary>
    internal void Enter()
    {
        _within = Around.Value;
        Around.Value = this;
    }

    /// <summary>Whether the code that asks is part of this run, however deep: it ends only once that code has.</summary>
    internal bool IsAround()
    {
        for (var run = Around.Value; run is not null; run = run._within)
        {
            if (ReferenceEquals(run, this))
            {
                return true;
            }
        }

        return false;
    }
}
