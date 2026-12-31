namespace Rask.Core.Querying;

/// <summary>A query on a page, as a save, an event or a sign-in reaches it, whatever its type.</summary>
internal interface ILiveQuery
{
    /// <summary>The component that declared it.</summary>
    Component Owner { get; }

    /// <summary>Its rows as a render reads them: <see cref="Query{T}.Data" />.</summary>
    object? Drawn => Held;

    /// <summary>Whether <paramref name="e" /> is one of the events it reads again on (<c>.On&lt;E&gt;()</c>).</summary>
    bool Hears(object e);

    /// <summary>A save it reads committed: change <paramref name="change" />, at <paramref name="at" />.</summary>
    void Outdated(long change, DateTimeOffset at);

    /// <summary>
    ///     The page's turn to read what a save outdated has come (<see cref="Live.LiveSessionBase.ReadBeforeDrawing" />): it
    ///     reads again unless it did since, and draws when the rows land.
    /// </summary>
    /// <returns>The read, to its end; completed when there is none.</returns>
    Task ReadOutdated() => Task.CompletedTask;

    /// <summary>The page cannot read now: whoever shows this is drawn, and reads, with the page's next render.</summary>
    void LeaveToTheNextRender()
    {
    }

    /// <summary>The session acts for another user: what it holds is not theirs to see.</summary>
    void Forget();

    /// <summary>Its component left the page: it reads nothing more.</summary>
    void Leave();

    /// <summary>Reads again now.</summary>
    Task Reload();

    /// <summary>
    ///     What its read brings now, read in the caller's flow — inside the transaction in progress there — and handed to
    ///     the caller alone: nothing the page shows or knows changes. Null when the read failed.
    /// </summary>
    Task<object?> ReadHere() => Task.FromResult(Held);

    /// <summary>
    ///     An event it reads again on (<c>.On&lt;E&gt;()</c>) reached its session at <paramref name="at" />: it reads again
    ///     unless what it holds was read since — a result its tenant's sessions share, outdated when the event was published,
    ///     is read once for them all.
    /// </summary>
    Task Heard(DateTimeOffset at);

    /// <summary>
    ///     The batch of deliveries that heard it is done (<see cref="ILiveQuery.Heard" /> inside one): it reads again
    ///     now, once for all of them, unless it read since.
    /// </summary>
    Task ReadOwed();

    /// <summary>What its owner's last render drew from it: the rows the page shows, for the versions they hold.</summary>
    object? Shown { get; }

    /// <summary>What its last read brought, drawn or not.</summary>
    object? Held => Shown;

    /// <summary>When <see cref="Shown" /> arrived (<see cref="System.Diagnostics.Stopwatch.GetTimestamp" />).</summary>
    long ShownAt { get; }

    /// <summary>What was drawn from it before <see cref="Shown" />; null when that is the first.</summary>
    object? ShownBefore => null;

    /// <summary>The aggregates its last read loaded by hand — <c>UpdateRequest.Of(id)</c> in the lambda — at their versions.</summary>
    IReadOnlyList<Live.ShownNote>? Notes { get; }

    /// <summary>
    ///     The aggregates its call site reads, as the generator found them; null when it did not describe the site. A row of
    ///     the app's own it projects carries the version of the one aggregate it reads (<see cref="Live.ShownScan" />).
    /// </summary>
    IReadOnlyList<Type>? Reads => null;

    /// <summary>The read in progress loaded an aggregate by hand.</summary>
    /// <param name="note">The aggregate, its id and the version it was read at.</param>
    void Note(Live.ShownNote note);
}
