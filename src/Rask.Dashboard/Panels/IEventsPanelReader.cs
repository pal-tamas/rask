namespace Rask.Dashboard.Panels;

/// <summary>The app's event catalogue: who hears what, and how each durable handler's rows stand in the outbox.</summary>
public interface IEventsPanelReader
{
    /// <summary>Every handler of every event, with its outbox backlog when it is durable.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<EventHandlerRow>> Rows(CancellationToken cancellationToken);
}
