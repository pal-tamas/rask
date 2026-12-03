namespace Rask.Cqrs;

/// <summary>
///     A save committed, writing rows of one entity. Published process-wide so that a page which did not make the
///     write hears about it — the half <c>IDataChanges</c> cannot do, being the saving session's own.
/// </summary>
/// <remarks>
///     <para>
///         Published for an entity a session's query reads (<see cref="LiveQueries" />), and consumed by
///         <c>Rask.Query</c>, which refetches the queries that read that entity. An application rarely names it:
///         a query keyed by the entity, or one declaring what it reads, is the whole of it.
///     </para>
///     <para>
///         The entity travels as a name rather than a <see cref="System.Type" /> so the same event crosses
///         the wire to a WebAssembly front end, where the server's <see cref="System.Type" /> means nothing.
///     </para>
///     <para>
///         <paramref name="At" /> is what lets a listener ignore the change it is replayed when it opens: a
///         subscription starts with the last value published, and a page that has just fetched is already showing
///         it. A query read since <paramref name="At" /> shows the change too — the writing session's own, refetched
///         as it saved — so only one read before it is refetched.
///     </para>
/// </remarks>
/// <param name="Entity">The full name of the entity type the save wrote.</param>
/// <param name="At">When the save committed.</param>
public sealed record DataChanged(string Entity, DateTimeOffset At) : IEvent
{
    /// <summary>
    ///     Which save of this process it was (<see cref="SavedChange" />), so the writing session, told of it twice, refetches
    ///     once; 0 when it came from elsewhere. Internal, so it never crosses the wire: another process's number means
    ///     nothing here.
    /// </summary>
    internal long Change { get; init; }
}
