namespace Rask.Dashboard.Panels;

/// <summary>One handler of one event, as the event catalogue shows it.</summary>
/// <param name="Event">The event's name.</param>
/// <param name="RaisedBy">Who raises it: <c>every save of Supply</c> for a lifecycle event, or <c>Raise / Publish</c>.</param>
/// <param name="Handler">The type that hears it.</param>
/// <param name="Kind">How it runs: <c>durable</c>, <c>job</c>, <c>immediate</c> or <c>page</c>.</param>
/// <param name="Pending">Its outbox rows not yet run (dead letters excluded).</param>
/// <param name="Retrying">Of those, the ones a failure is backing off.</param>
/// <param name="DeadLetters">Its rows that ran out of attempts, waiting for a replay.</param>
/// <param name="Lag">How long its oldest pending row has waited; null with none.</param>
public sealed record EventHandlerRow(
    string Event,
    string RaisedBy,
    string Handler,
    string Kind,
    int Pending,
    int Retrying,
    int DeadLetters,
    TimeSpan? Lag);
