using System.ComponentModel;

namespace Rask.Cqrs;

/// <summary>One handler of one event, as the app's build registered it — a row of the dashboard's event catalogue.</summary>
/// <param name="Event">The event.</param>
/// <param name="Handler">The type that hears it: an aggregate, a static class, a component.</param>
/// <param name="Kind">How it runs: <c>durable</c>, <c>immediate</c> or <c>page</c> — the dashboard names a durable one that runs as a job <c>job</c>.</param>
/// <param name="Stored">The name its outbox rows carry, for a durable one or a job; null otherwise.</param>
/// <remarks>Public only so the dashboard can list them; an application does not.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed record EventSubscriber(Type Event, Type Handler, string Kind, string? Stored);
