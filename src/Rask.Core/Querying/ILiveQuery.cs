namespace Rask.Core.Querying;

/// <summary>A query on a page, as a save, an event or a sign-in reaches it, whatever its type.</summary>
internal interface ILiveQuery
{
    /// <summary>The component that declared it.</summary>
    Component Owner { get; }

    /// <summary>Whether <paramref name="e" /> is one of the events it reads again on (<c>.On&lt;E&gt;()</c>).</summary>
    bool Hears(object e);

    /// <summary>A save it reads committed: change <paramref name="change" />, at <paramref name="at" />.</summary>
    void Outdated(long change, DateTimeOffset at);

    /// <summary>The session acts for another user: what it holds is not theirs to see.</summary>
    void Forget();

    /// <summary>Its component left the page: it reads nothing more.</summary>
    void Leave();

    /// <summary>Reads again now.</summary>
    Task Reload();

    /// <summary>What its owner's last render drew from it: the rows the page shows, for the versions they hold.</summary>
    object? Shown { get; }

    /// <summary>When <see cref="Shown" /> arrived (<see cref="System.Diagnostics.Stopwatch.GetTimestamp" />).</summary>
    long ShownAt { get; }

    /// <summary>The aggregates its last read loaded by hand — <c>UpdateRequest.Of(id)</c> in the lambda — at their versions.</summary>
    IReadOnlyList<Live.ShownNote>? Notes { get; }

    /// <summary>The read in progress loaded an aggregate by hand.</summary>
    /// <param name="note">The aggregate, its id and the version it was read at.</param>
    void Note(Live.ShownNote note);
}
