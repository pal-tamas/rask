using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     A write a component sends — an entry — and its state to show anywhere on the page:
///     <c>Command Close =&gt; Command(() =&gt; Periods.StartClosing(Id, v));</c>.
/// </summary>
/// <remarks>
///     A button bound to it (<c>.OnClick(Close)</c>) is disabled with a spinner while it runs, and a refusal is said in a
///     toast with its sentence — exactly what a lambda written straight into the handler does. Name one only to show its
///     state elsewhere or to send it from two places.
/// </remarks>
public sealed class Command
{
    private readonly CommandState _state = new();
    private readonly Func<Task> _run;

    internal Command(Func<Task> run) => _run = run;

    /// <summary>A send is on its way.</summary>
    public bool IsPending => _state.IsPending;

    /// <summary>What the last send threw, or null.</summary>
    public Exception? Error => _state.Error;

    /// <summary>Sends it. A failure stays on <see cref="Error" /> and is thrown on, for the handler to answer.</summary>
    /// <returns>The send.</returns>
    public Task Send() => _state.Send(None.Value, async () =>
    {
        await _run().ConfigureAwait(false);
        return None.Value;
    });

    /// <summary>Clears <see cref="Error" />.</summary>
    public void Reset() => _state.Reset();

    /// <summary>
    ///     A command is a handler: <c>.OnClick(Close)</c>. A delegate rather than a <see cref="Callback" />, so a
    ///     <c>null</c> handed to an event never reads as a command.
    /// </summary>
    /// <param name="command">The command to send on the event.</param>
    public static implicit operator Func<Task>(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.Send;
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
