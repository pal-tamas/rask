namespace Rask.Core.Querying;

/// <summary>
///     The query whose read is in progress in this flow: where an aggregate its lambda loads by hand —
///     <c>Query(() =&gt; Supply.UpdateRequest.Of(Id))</c> — is noted as shown (<see cref="Live.ShownVersions" />).
/// </summary>
internal static class QueryReads
{
    private static readonly AsyncLocal<ILiveQuery?> Reading = new();

    /// <summary>The query reading in this flow, or null outside every read.</summary>
    internal static ILiveQuery? Current => Reading.Value;

    /// <summary>Makes <paramref name="query" /> the one reading until the scope is disposed.</summary>
    internal static Scope Enter(ILiveQuery query)
    {
        Live.PageReads.Register();
        var previous = Reading.Value;
        Reading.Value = query;
        return new Scope(previous);
    }

    /// <summary>Puts back the query that was reading before. A struct, so entering allocates nothing more than the flow does.</summary>
    internal readonly struct Scope(ILiveQuery? previous) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => Reading.Value = previous;
    }
}
