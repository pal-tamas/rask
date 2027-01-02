using Rask.Core.Querying;

namespace Rask.Core.Live;

/// <summary>
///     What a page showed at one moment — as a <c>.Confirm(…)</c> was asked: the rows its queries had drawn and the loads
///     made by hand, kept so that the write a yes makes is judged by what the reader was asked about, not by what the
///     page has read behind the dialog since (<see cref="ShownVersions" />).
/// </summary>
/// <remarks>References only: a query hands its component new rows with every read, and those it handed before stay as they were.</remarks>
internal sealed class ShownThen
{
    private readonly Dictionary<ILiveQuery, Drawn> _queries = new(ReferenceEqualityComparer.Instance);
    private readonly List<(Component Component, ShownNote Note)> _notes;

    private ShownThen(List<(Component Component, ShownNote Note)> notes) => _notes = notes;

    /// <summary>
    ///     What the page rooted at <paramref name="root" /> showed at <paramref name="at" />, a moment at most one read of
    ///     its rows ago (a Stopwatch timestamp); null for a page that shows nothing it read.
    /// </summary>
    internal static ShownThen? On(Component root, long at)
    {
        var notes = ShownVersions.Of(root).AllNotes();
        var queries = LiveQueries.Any && root.RenderHandle is { } page ? LiveQueries.Of(page) : [];
        if (notes.Count == 0 && queries.Length == 0)
        {
            return null;
        }

        var then = new ShownThen(notes);
        foreach (var query in queries)
        {
            then._queries[query] = Drawn.By(query, at);
        }

        return then;
    }

    /// <summary>What <paramref name="query" /> had drawn; what it draws now, for one declared since.</summary>
    internal Drawn Of(ILiveQuery query) => _queries.TryGetValue(query, out var drawn) ? drawn : Drawn.By(query);

    /// <summary>The loads of the aggregate keyed <paramref name="key" /> the page's components had made by hand.</summary>
    internal List<(Component Component, ShownNote Note)> NotesOf(Type aggregate, object key) =>
        _notes.FindAll(found => found.Note.Is(aggregate, key));

    /// <summary>What a query's owner drew from it: the rows, when they arrived, and the loads their read made.</summary>
    internal readonly record struct Drawn(object? Shown, long At, IReadOnlyList<ShownNote>? Notes)
    {
        /// <summary>What <paramref name="query" />'s owner draws from it now.</summary>
        internal static Drawn By(ILiveQuery query) => new(query.Shown, query.ShownAt, query.Notes);

        /// <summary>What it drew at <paramref name="at" />: the rows before, when those it draws now came later.</summary>
        internal static Drawn By(ILiveQuery query, long at) =>
            query.ShownAt > at && query.ShownBefore is { } before ? new(before, at, query.Notes) : By(query);
    }
}
