namespace Rask.Core;

/// <summary>
///     How the last run of a command stands: not run, running, done, refused by the app's rules, or failed by a fault.
/// </summary>
/// <remarks>
///     <code>
///     Close.State is Refused no ? Ui.Callout.Danger[no.Sentence] : null
///     </code>
///     <see cref="Refused" /> is the app saying no, in a sentence for the reader; <see cref="Faulted" /> is a fault of the
///     program, which the log has. A run called off is no failure: the command is <see cref="Idle" /> again.
/// </remarks>
public union CommandState(Idle, Running, Done, Refused, Faulted);
