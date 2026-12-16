namespace Rask;

/// <summary>The runtime snapshot of the event-fan-out knobs from <see cref="EventOptions"/>.</summary>
internal sealed class EventExecutionOptions
{
    internal static readonly EventExecutionOptions Default = new();

    public EventPublishStrategy PublishStrategy { get; init; } = EventPublishStrategy.Sequential;

    public bool StopOnFirstException { get; init; } = true;
}
