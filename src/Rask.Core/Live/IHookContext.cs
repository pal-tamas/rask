namespace Rask.Core.Live;

/// <summary>A context a lifecycle hook goes on in after an await: it knows which render started the hook.</summary>
internal interface IHookContext
{
    /// <summary>How many renders in a row the walk that started the hook was (<see cref="IRenderHandle.RendersInARow" />).</summary>
    int Depth { get; }

    /// <summary>Whose turn the hook takes: which page it is a hook of.</summary>
    PageTurn? Turn { get; }

    /// <summary>
    ///     Notes that the hook asks for a render, and answers whether it has asked so often that it polls, as a timer does: a
    ///     hook a loop goes through asks a few times, at its awaits, and ends.
    /// </summary>
    bool Polls();
}
