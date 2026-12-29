namespace Rask.Core;

/// <summary>The command's last run failed by a fault of the program, not by a rule (<see cref="CommandState" />).</summary>
/// <param name="Error">What it threw. Its message is written for the log, not for the reader.</param>
public sealed record Faulted(Exception Error);
