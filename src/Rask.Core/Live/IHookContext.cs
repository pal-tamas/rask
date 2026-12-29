namespace Rask.Core.Live;

/// <summary>A context a lifecycle hook goes on in after an await: it knows which render started the hook.</summary>
internal interface IHookContext
{
    /// <summary>How many renders in a row the walk that started the hook was (<see cref="IRenderHandle.RendersInARow" />).</summary>
    int Depth { get; }

    /// <summary>
    ///     Notes that the hook asks for a render, and answers whether it may have before: one that asks again and again from
    ///     long ago polls, as a timer does, where a loop's hooks each ask as they end.
    /// </summary>
    bool AsksAgain();
}
