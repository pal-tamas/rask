using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     A write a component sends with an argument — a row's id — and its state per argument:
///     <c>Command&lt;PeriodId&gt; Delete =&gt; Command((PeriodId id) =&gt; Periods.Delete(id));</c>.
/// </summary>
/// <typeparam name="TArg">What each send is about.</typeparam>
public sealed class Command<TArg>
    where TArg : notnull
{
    private readonly CommandState _state = new();
    private readonly Func<TArg, Task> _run;

    internal Command(Func<TArg, Task> run) => _run = run;

    /// <summary>A send is on its way, for any argument.</summary>
    public bool IsPending => _state.IsPending;

    /// <summary>What the last send threw, or null.</summary>
    public Exception? Error => _state.Error;

    /// <summary>A send for <paramref name="argument" /> is on its way — the row's own button.</summary>
    /// <param name="argument">The argument a send was for.</param>
    /// <returns>Whether one is.</returns>
    public bool IsPendingFor(TArg argument) => _state.IsPendingFor(argument);

    /// <summary>Sends it for <paramref name="argument" />. A failure stays on <see cref="Error" /> and is thrown on.</summary>
    /// <param name="argument">What this send is about.</param>
    /// <returns>The send.</returns>
    public Task Send(TArg argument) => _state.Send(argument, async () =>
    {
        await _run(argument).ConfigureAwait(false);
        return Command.None.Value;
    });

    /// <summary>Clears <see cref="Error" />.</summary>
    public void Reset() => _state.Reset();
}
