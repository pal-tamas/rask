using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     A write a component sends with an argument that answers with what it made — the saved aggregate:
///     <c>Command&lt;DriverName, Driver&gt; Add =&gt; Command((DriverName name) =&gt; Driver.Create(name));</c>.
/// </summary>
/// <typeparam name="TArg">What each send is about.</typeparam>
/// <typeparam name="TResult">What a send answers with.</typeparam>
public sealed class Command<TArg, TResult>
    where TArg : notnull
{
    private readonly CommandState _state = new();
    private readonly Func<TArg, Task<TResult>> _run;

    internal Command(Func<TArg, Task<TResult>> run) => _run = run;

    /// <summary>A send is on its way, for any argument.</summary>
    public bool IsPending => _state.IsPending;

    /// <summary>What the last send threw, or null.</summary>
    public Exception? Error => _state.Error;

    /// <summary>What the last send that succeeded answered with, or <c>default</c>.</summary>
    public TResult? Data => _state.Data is TResult data ? data : default;

    /// <summary>A send for <paramref name="argument" /> is on its way.</summary>
    /// <param name="argument">The argument a send was for.</param>
    /// <returns>Whether one is.</returns>
    public bool IsPendingFor(TArg argument) => _state.IsPendingFor(argument);

    /// <summary>Sends it for <paramref name="argument" />. A failure stays on <see cref="Error" /> and is thrown on.</summary>
    /// <param name="argument">What this send is about.</param>
    /// <returns>What it answered with.</returns>
    public Task<TResult> Send(TArg argument) => _state.Send(argument, () => _run(argument));

    /// <summary>Clears <see cref="Error" /> and <see cref="Data" />.</summary>
    public void Reset() => _state.Reset();
}
