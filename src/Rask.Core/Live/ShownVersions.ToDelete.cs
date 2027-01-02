using Rask.Core.Forms;
using Rask.Core.Querying;
using Rask.Values;

namespace Rask.Core.Live;

// What a delete is judged against: the forms open over the aggregate — a list behind one may have been read again since the
// form was filled — and what the pressed button stands nearest to, a row of a list or a load made by hand.
internal sealed partial class ShownVersions
{
    /// <summary>
    ///     What the page rooted at <paramref name="root" /> shows of the aggregate keyed <paramref name="key" /> to the reader
    ///     whose press <paramref name="owner" /> handles; null when it never showed it and none was handed over —
    ///     <paramref name="held" /> is the version of the aggregate the delete was handed, which the page may never have shown.
    ///     A press that answers a question is judged by <paramref name="then" />, what the page showed as it was asked.
    /// </summary>
    internal ShownToDelete? ToDelete(
        Component owner, Component? root, Type aggregate, Type? face, object key, RowVersion? held, ShownThen? then = null)
    {
        var parents = new Dictionary<Component, Component>(ReferenceEqualityComparer.Instance);
        root?.MapParents(parents);

        var places = parents.Keys.OfType<IShownForm>().Select(form => form.Over(aggregate, key)).OfType<ShownPlace>().ToList();
        var nearest = Nearest(owner, parents, aggregate, face, key, then);
        if (held is { } given && (nearest is null || given < nearest.Version))
        {
            nearest = Loaded(aggregate, key, given, then) ?? ShownPlace.Of(given, read: null);
        }

        if (nearest is not null)
        {
            places.Add(nearest);
        }

        // The page's own save, and what the reader was told, are known before the page shows them.
        var oldest = places.Count > 0 ? places.Min(static place => place.Version) : (RowVersion?)null;
        if (Known(aggregate, key) is { } known && (oldest is null || known.Version > oldest))
        {
            return new ShownToDelete(this, owner, aggregate, key, known.Version, SinceTold(places, known));
        }

        return oldest is { } shown ? new ShownToDelete(this, owner, aggregate, key, shown, places) : null;
    }

    // What the reader was told is stored now replaces every place that shows something older.
    private static List<ShownPlace> SinceTold(List<ShownPlace> places, (RowVersion Version, StoredFields? Told) known)
    {
        var since = known.Told is null ? places : places.Where(place => place.Version >= known.Version).ToList();
        return since.Count > 0 ? since : [ShownPlace.Of(known.Version, known.Told)];
    }

    private (RowVersion Version, StoredFields? Told)? Known(Type aggregate, object key)
    {
        lock (_gate)
        {
            return _own.TryGetValue((aggregate, key), out var known) ? known : null;
        }
    }

    // The place whose component is the fewest steps up from the button, one on the way before one beside it, and of
    // several there the latest read. A component no longer drawn is on no way and comes last.
    private ShownPlace? Nearest(
        Component owner, Dictionary<Component, Component> parents, Type aggregate, Type? face, object key, ShownThen? then)
    {
        var way = new Dictionary<Component, int>(ReferenceEqualityComparer.Instance);
        Component? at = owner;
        while (at is not null && way.TryAdd(at, way.Count))
        {
            at = parents.GetValueOrDefault(at);
        }

        return Places(owner, aggregate, face, key, then)
            .OrderBy(found => StepsUp(found.Component, way, parents))
            .ThenBy(found => way.ContainsKey(found.Component) ? 0 : 1)
            .ThenByDescending(static found => found.At)
            .Select(static found => found.Place)
            .FirstOrDefault();
    }

    private static int StepsUp(Component component, Dictionary<Component, int> way, Dictionary<Component, Component> parents)
    {
        for (Component? at = component; at is not null; at = parents.GetValueOrDefault(at))
        {
            if (way.TryGetValue(at, out var steps))
            {
                return steps;
            }
        }

        return int.MaxValue;
    }

    private List<(Component Component, long At, ShownPlace Place)> Places(
        Component owner, Type aggregate, Type? face, object key, ShownThen? then)
    {
        List<(Component, long, ShownPlace)> places = [];
        var handle = PageOf(owner);
        foreach (var query in LiveQueries.Reading([aggregate]).Where(q => ReferenceEquals(PageOf(q.Owner), handle)))
        {
            var drawn = then?.Of(query) ?? ShownThen.Drawn.By(query);
            if (In(query, drawn, aggregate, face, key) is { } place)
            {
                places.Add((query.Owner, drawn.At, place));
            }
        }

        foreach (var (component, note) in NotesOf(aggregate, key, then))
        {
            // A form's own load is what it was filled with, before the reader typed: the form answers for it.
            if (component is not IShownForm form || form.Over(aggregate, key) is null)
            {
                places.Add((component, note.At, ShownPlace.Of(note.Version, note.Read)));
            }
        }

        return places;
    }

    private ShownPlace? Loaded(Type aggregate, object key, RowVersion version, ShownThen? then) =>
        NotesOf(aggregate, key, then).Where(found => found.Note.Version == version).Select(static found => ShownPlace.Of(found.Note.Version, found.Note.Read)).FirstOrDefault();

    private List<(Component Component, ShownNote Note)> NotesOf(Type aggregate, object key, ShownThen? then) =>
        then?.NotesOf(aggregate, key) ?? AllNotes().FindAll(found => found.Note.Is(aggregate, key));

    /// <summary>Every load the page's components made by hand, as they hold it now.</summary>
    internal List<(Component Component, ShownNote Note)> AllNotes()
    {
        List<(Component, ShownNote)> found = [];
        lock (_gate)
        {
            foreach (var (component, notes) in _notes)
            {
                found.AddRange(notes.Select(note => (component, note)));
            }
        }

        return found;
    }

    // What a query shows of it, read again to be compared: the request it drew, the row it drew, or what its lambda loaded.
    private static ShownPlace? In(ILiveQuery query, ShownThen.Drawn then, Type aggregate, Type? face, object key)
    {
        if (OfRequest(query, then.Shown, aggregate, key) is { } request)
        {
            return request;
        }

        // A request is typed into, so what it holds now is not what was shown of the aggregate: what it was loaded from is.
        var projected = query.Reads is [var only] && only == aggregate;
        if (then.Shown is IStoredFields || ShownScan.FindRow(then.Shown, aggregate, face, key, projected) is not { } drawn)
        {
            return NoteIn(then.Notes, aggregate, key) is { } loaded ? ShownPlace.Of(loaded.Version, loaded.Read) : null;
        }

        var shown = StoredFields.OfRow(drawn.Row, drawn.Whole);
        return new ShownPlace(drawn.Version, async (_, version) =>
        {
            var held = await ReadAgain(query, data => Row(data)?.Version >= version).ConfigureAwait(false);
            return Row(held) is { } now && now.Version >= version && StoredFields.OfRow(now.Row, now.Whole).ShowsAs(shown);
        });

        ShownScan.ShownRow? Row(object? data) => ShownScan.FindRow(data, aggregate, face, key, projected);
    }

    /// <summary>
    ///     The place of an entry's <paramref name="request" /> read through <paramref name="query" />, or null when it is not
    ///     one read off that aggregate: judged as its entry judges it, by every value it was read as and by those given to
    ///     members it cannot be read. Told, it is taken to be read as the aggregate stands now, as after a refused save.
    /// </summary>
    internal static ShownPlace? OfRequest(ILiveQuery query, object? request, Type aggregate, object key)
    {
        if (request is not IStoredFields form || RequestReading.Of(request) is not { } reading || !Equals(reading.Key, key)
            || NoteIn(query.Notes, aggregate, key) is null)
        {
            return null;
        }

        RequestReading? stored = null;
        return new ShownPlace(reading.Version, async (_, version) =>
        {
            var held = await ReadAgain(query, data => Read(data)?.Version >= version).ConfigureAwait(false);
            stored = Read(held) is { } now && now.Version >= version ? now : null;
            return stored is not null && stored.Fields.ShowsAs(reading.Fields) && reading.Fields.GivesAs(StoredFields.Of(form)!);
        })
        {
            MovesOn = () =>
            {
                if (stored is not null)
                {
                    form.Version = stored.Version;
                    RequestReading.Remember(request, stored);
                }
            },
        };

        static RequestReading? Read(object? data) => data is null ? null : RequestReading.Of(data);
    }

    private static ShownNote? NoteIn(IReadOnlyList<ShownNote>? notes, Type aggregate, object key) =>
        notes?.Where(note => note.Is(aggregate, key)).Select(static note => (ShownNote?)note).LastOrDefault();

    // What the query reads now. A read already on its way may have begun before the save it is asked about: it is waited
    // for, and read once more. Inside a transaction of the app's own it is read as part of that, and the page is left as
    // it is: a read beside it would wait for the rows it locked.
    private static async Task<object?> ReadAgain(ILiveQuery query, Func<object?, bool> isCurrent)
    {
        if (SpawnedWork.InProgress?.Invoke() == true)
        {
            return await query.ReadHere().ConfigureAwait(false);
        }

        await query.Reload().ConfigureAwait(false);
        if (!isCurrent(query.Held))
        {
            await query.Reload().ConfigureAwait(false);
        }

        return query.Held;
    }
}
