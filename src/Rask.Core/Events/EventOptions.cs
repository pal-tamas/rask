namespace Rask;

/// <summary>
/// Configures <c>AddRaskEvents</c>: how an event's handlers run. Handlers themselves are discovered by the source
/// generator — you never list them here.
/// </summary>
/// <settings section="Rask:Events" page="outbox" says="how an event's listeners run" />
public sealed class EventOptions
{
    /// <summary>How an event's handlers are run. Defaults to <see cref="EventPublishStrategy.Sequential"/>.</summary>
    public EventPublishStrategy EventPublishStrategy { get; set; } = EventPublishStrategy.Sequential;

    /// <summary>
    /// When running events <see cref="EventPublishStrategy.Sequential"/>ly, whether the
    /// first handler failure stops the run and rethrows (default), or every handler runs and failures
    /// are collected into an <see cref="AggregateException"/>.
    /// </summary>
    public bool StopOnFirstEventException { get; set; } = true;

    internal void Validate()
    {
        if (!Enum.IsDefined(EventPublishStrategy))
        {
            throw new InvalidOperationException(
                $"{nameof(EventPublishStrategy)} has an invalid value: {EventPublishStrategy}.");
        }
    }
}
