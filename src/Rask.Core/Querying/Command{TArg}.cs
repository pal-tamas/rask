using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     A write a component runs with an argument — a row's id, a form's request — and its state:
///     <c>Command&lt;DriverId&gt; Remove =&gt; Command((DriverId id) =&gt; Driver.Delete(id));</c>.
/// </summary>
/// <remarks>
///     <para>
///         A form takes one as its submit: <c>Ui.Form.Model(Model).OnSubmit(Save)[…]</c> with
///         <c>Command&lt;Driver.CreateRequest&gt; Save =&gt; Command((Driver.CreateRequest r) =&gt; Driver.Create(r));</c>.
///     </para>
///     <para>
///         It runs once at a time for each argument: <see cref="Run" /> for one it is running for joins that run, and different
///         arguments run beside each other. Arguments are compared by value, so an id or a record is one argument however often
///         it is made.
///     </para>
/// </remarks>
/// <typeparam name="TArg">What each run is about.</typeparam>
public sealed class Command<TArg>
    where TArg : notnull
{
    private readonly CommandRuns _runs = new();
    private readonly Func<TArg, Task> _run;
    private Func<Task>? _onSuccess;

    internal Command(Func<TArg, Task> run) => _run = run;

    /// <summary>How the last run to begin stands, whatever its argument.</summary>
    public CommandState<TArg> State => _runs.State switch
    {
        Running<TArg> running => running,
        Done done => done,
        Refused refused => refused,
        Faulted faulted => faulted,
        _ => Idle.Instance,
    };

    /// <summary>Whether it is running for <paramref name="argument" /> — the row's own button: <c>.Loading(Remove.IsRunning(d.Id))</c>.</summary>
    /// <param name="argument">What a run is about.</param>
    /// <returns>Whether one is.</returns>
    public bool IsRunning(TArg argument) => _runs.IsRunning(argument);

    /// <summary>Runs it for <paramref name="argument" />, or joins the run for it on its way. A failure stays in <see cref="State" /> and is thrown on.</summary>
    /// <param name="argument">What this run is about.</param>
    /// <returns>The run.</returns>
    public Task Run(TArg argument) => _runs.Run(argument, new Running<TArg>(argument), async () =>
    {
        // On the caller's own context, as OnSuccess is the page's code.
        await _run(argument);
        if (_onSuccess is { } then)
        {
            await then();
        }

        return Command.None.Value;
    }, static _ => Done.Instance);

    /// <summary>What follows a run that succeeded: <c>Command((DriverId id) =&gt; Driver.Delete(id)).OnSuccess(() =&gt; Toast.Success("Removed."))</c>.</summary>
    /// <param name="then">Runs before the command is <see cref="Done" />.</param>
    /// <returns>This command.</returns>
    public Command<TArg> OnSuccess(Action then)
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
    public Command<TArg> OnSuccess(Func<Task> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        _onSuccess = then;
        return this;
    }

    /// <summary>Forgets the last run: <see cref="State" /> is <see cref="Idle" /> again.</summary>
    public void Reset() => _runs.Reset();

    /// <summary>A command is the handler of what hands it its argument: a form's <c>.OnSubmit(Save)</c>.</summary>
    /// <param name="command">The command to run on the event.</param>
    public static implicit operator Func<TArg, Task>(Command<TArg> command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.Run;
    }
}
