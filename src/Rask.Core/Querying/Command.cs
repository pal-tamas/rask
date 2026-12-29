using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     A write a component runs — an entry — and its state to show anywhere on the page:
///     <c>Command Close =&gt; Command(() =&gt; Period.Close(Id));</c>.
/// </summary>
/// <remarks>
///     <para>
///         A button takes it as its handler (<c>.OnClick(Close)</c>) and is disabled with a spinner while it runs; a refusal is
///         said in a toast with its sentence — what a lambda written straight into the handler does. Name one to show its
///         <see cref="State" /> elsewhere, or to run it from two places.
///     </para>
///     <para>
///         It runs once at a time: a <see cref="Run" /> while it is running joins the run on its way.
///     </para>
/// </remarks>
public sealed class Command
{
    private readonly CommandRuns _runs = new();
    private readonly Func<Task> _run;
    private Func<Task>? _onSuccess;

    internal Command(Func<Task> run) => _run = run;

    /// <summary>How the last run stands: <c>Close.State is Refused no ? P[no.Sentence] : null</c>.</summary>
    public CommandState State => _runs.State switch
    {
        Running running => running,
        Done done => done,
        Refused refused => refused,
        Faulted faulted => faulted,
        _ => Idle.Instance,
    };

    /// <summary>Whether it is running.</summary>
    public bool IsRunning => _runs.IsRunning(None.Value);

    /// <summary>Runs it, or joins the run on its way. A failure stays in <see cref="State" /> and is thrown on, for the handler to answer.</summary>
    /// <returns>The run.</returns>
    public Task Run() => _runs.Run(None.Value, Running.Instance, async () =>
    {
        // On the caller's own context, as OnSuccess is the page's code.
        await _run();
        if (_onSuccess is { } then)
        {
            await then();
        }

        return None.Value;
    }, static _ => Done.Instance);

    /// <summary>What follows a run that succeeded: <c>Command(() =&gt; Period.Close(Id)).OnSuccess(() =&gt; Toast.Success("Closed."))</c>.</summary>
    /// <param name="then">Runs before the command is <see cref="Done" />.</param>
    /// <returns>This command.</returns>
    public Command OnSuccess(Action then)
    {
        ArgumentNullException.ThrowIfNull(then);
        return OnSuccess(() =>
        {
            then();
            return Task.CompletedTask;
        });
    }

    /// <summary>What follows a run that succeeded, awaited before the command is <see cref="Done" />.</summary>
    /// <param name="then">What follows.</param>
    /// <returns>This command.</returns>
    public Command OnSuccess(Func<Task> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        _onSuccess = then;
        return this;
    }

    /// <summary>Forgets the last run: <see cref="State" /> is <see cref="Idle" /> again.</summary>
    public void Reset() => _runs.Reset();

    /// <summary>
    ///     A command is a handler: <c>.OnClick(Close)</c>. A delegate rather than a <see cref="Callback" />, so a
    ///     <c>null</c> handed to an event never reads as a command.
    /// </summary>
    /// <param name="command">The command to run on the event.</param>
    public static implicit operator Func<Task>(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.Run;
    }

    /// <summary>The argument of a command that takes none.</summary>
    internal sealed class None
    {
        internal static readonly None Value = new();

        private None()
        {
        }
    }
}
