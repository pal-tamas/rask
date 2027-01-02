using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     A write a component runs with an argument that answers with what it made — the saved aggregate:
///     <c>Command&lt;Driver.CreateRequest, Driver&gt; Add =&gt; Command((Driver.CreateRequest r) =&gt; Driver.Create(r));</c>.
/// </summary>
/// <remarks>
///     What it answered is in <see cref="Done{TResult}" />, and handed to <see cref="OnSuccess(Action{TResult})" />:
///     <c>.OnSuccess(driver =&gt; Routes.DriverPage(driver.Id).Go())</c>. It runs once at a time for each argument, as
///     <see cref="Command{TArg}" /> does.
/// </remarks>
/// <typeparam name="TArg">What each run is about.</typeparam>
/// <typeparam name="TResult">What a run answers with.</typeparam>
public sealed class Command<TArg, TResult>
    where TArg : notnull
{
    private readonly CommandRuns _runs = new();
    private readonly Func<TArg, Task<TResult>> _run;
    private Func<TResult, Task>? _onSuccess;

    internal Command(Func<TArg, Task<TResult>> run) => _run = run;

    /// <summary>How the last run to begin stands, whatever its argument.</summary>
    public CommandState<TArg, TResult> State => _runs.State switch
    {
        Running<TArg> running => running,
        Done<TResult> done => done,
        Refused refused => refused,
        Faulted faulted => faulted,
        _ => Idle.Instance,
    };

    /// <summary>Whether it is running for <paramref name="argument" />.</summary>
    /// <param name="argument">What a run is about.</param>
    /// <returns>Whether one is.</returns>
    public bool IsRunning(TArg argument) => _runs.IsRunning(argument);

    /// <summary>Runs it for <paramref name="argument" />, or joins the run for it on its way. A failure stays in <see cref="State" /> and is thrown on.</summary>
    /// <param name="argument">What this run is about.</param>
    /// <returns>What it answered with.</returns>
    public Task<TResult> Run(TArg argument) => _runs.Run(argument, new Running<TArg>(argument), async () =>
    {
        // On the caller's own context, as OnSuccess is the page's code.
        var result = await _run(argument);
        if (_onSuccess is { } then)
        {
            await then(result);
        }

        return result;
    }, static result => new Done<TResult>(result));

    /// <summary>What follows a run that succeeded, handed what it answered.</summary>
    /// <param name="then">Runs before the command is <see cref="Done{TResult}" />.</param>
    /// <returns>This command.</returns>
    public Command<TArg, TResult> OnSuccess(Action<TResult> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        return OnSuccess(result =>
        {
            then(result);
            return Task.CompletedTask;
        });
    }

    /// <summary>What follows a run that succeeded, handed what it answered and awaited before the command is <see cref="Done{TResult}" />.</summary>
    /// <param name="then">What follows.</param>
    /// <returns>This command.</returns>
    public Command<TArg, TResult> OnSuccess(Func<TResult, Task> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        _onSuccess = then;
        return this;
    }

    /// <summary>Forgets the last run: <see cref="State" /> is <see cref="Idle" /> again.</summary>
    public void Reset() => _runs.Reset();

    /// <summary>A command is the handler of what hands it its argument: a form's <c>.OnSubmit(Add)</c>.</summary>
    /// <param name="command">The command to run on the event.</param>
    public static implicit operator Func<TArg, Task>(Command<TArg, TResult> command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.Run;
    }
}
