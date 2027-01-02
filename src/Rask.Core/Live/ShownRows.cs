using System.Collections.Concurrent;
using System.Globalization;
using Rask.Core.Forms;
using Rask.Core.Querying;
using Rask.Values;

namespace Rask.Core.Live;

/// <summary>
///     The rows a page shows and the version of each, in numbers that are the same in every process: what its queries have drawn, and what its components loaded
///     by hand.
/// </summary>
/// <remarks>
///     For a submit that comes without the page's runtime: the page is drawn again for it, and would know only the newest versions. A row without a
///     <c>Version</c> is not in it, as no write of such a row is checked on a live page either.
/// </remarks>
internal sealed class ShownRows
{
    private const ulong FnvStart = 14695981039346656037;
    private const ulong FnvPrime = 1099511628211;

    private static readonly ConcurrentDictionary<Type, ulong> TypeNumbers = new();

    private readonly Dictionary<ulong, int> _versions;

    // Each row as it is on the page; none for rows that were told to us as numbers.
    private readonly List<(Type Type, object Key, ulong Row)> _here = [];

    internal ShownRows(Dictionary<ulong, int> versions) => _versions = versions;

    /// <summary>Each row's number, and the version it is shown at.</summary>
    internal IReadOnlyDictionary<ulong, int> Versions => _versions;

    /// <summary>All of it as one number; 0 for a page that shows no row with a version.</summary>
    internal ulong Digest
    {
        get
        {
            // In no order of their own, so each is mixed through and they are added up. It is sealed where it is told: nobody can look for two that meet.
            var sum = 0UL;
            foreach (var (row, version) in _versions)
            {
                sum += Mixed(row ^ Mixed((uint)version + 1UL));
            }

            return sum;
        }
    }

    /// <summary>The rows the page rooted at <paramref name="root" /> shows.</summary>
    internal static ShownRows Of(Component root)
    {
        var rows = new ShownRows([]);
        foreach (var (_, note) in ShownVersions.NotesOn(root))
        {
            rows.Add(note.Aggregate, note.Key, note.Version);
        }

        foreach (var query in LiveQueries.Any && root.RenderHandle is { } page ? LiveQueries.Of(page) : [])
        {
            // A query of one aggregate shows nothing else, whatever shape it gives its rows.
            var only = query.Reads is [var one] ? one : null;
            ShownScan.EachRow(query.Shown, (type, key, version) => rows.Add(only ?? type, key, version));
            foreach (var note in query.Notes ?? [])
            {
                rows.Add(note.Aggregate, note.Key, note.Version);
            }
        }

        return rows;
    }

    /// <summary>The version the aggregate keyed <paramref name="key" /> was shown at, itself or as its read face; null when it was not.</summary>
    internal RowVersion? VersionOf(Type aggregate, Type? face, object key)
    {
        int? oldest = null;
        foreach (var type in face is null ? [aggregate] : (ReadOnlySpan<Type>)[aggregate, face])
        {
            if (_versions.TryGetValue(NumberOf(type, key), out var version) && (oldest is null || version < oldest))
            {
                oldest = version;
            }
        }

        return oldest is { } shown ? new RowVersion(shown) : null;
    }

    /// <summary>Whether a form of the page rooted at <paramref name="root" />, whose rows these are, is open over one that <paramref name="before" /> does not hold as it is now.</summary>
    internal bool AFormsOwnChanged(Component root, ShownRows before)
    {
        var parents = new Dictionary<Component, Component>(ReferenceEqualityComparer.Instance);
        root.MapParents(parents);
        IShownForm[] forms = [.. parents.Keys.OfType<IShownForm>()];
        return forms.Length > 0 && _here.Exists(row =>
            (!before._versions.TryGetValue(row.Row, out var version) || version != _versions[row.Row])
            && Array.Exists(forms, form => form.Over(row.Type, row.Key) is not null));
    }

    // Shown twice, at two versions, it is the older one the reader may have read.
    private void Add(Type type, object key, RowVersion version)
    {
        var row = NumberOf(type, key);
        if (_versions.TryGetValue(row, out var known))
        {
            _versions[row] = Math.Min(known, version.Value);
            return;
        }

        _versions[row] = version.Value;
        _here.Add((type, key, row));
    }

    // The same in every process, which no GetHashCode of a text is.
    private static ulong NumberOf(Type type, object key)
    {
        var start = TypeNumbers.GetOrAdd(type, static type => Of(type.FullName, FnvStart));
        Span<char> text = stackalloc char[64];
        return Mixed(key is ISpanFormattable formattable && formattable.TryFormat(text, out var written, default, CultureInfo.InvariantCulture)
            ? Of(text[..written], start)
            : Of(Convert.ToString(key, CultureInfo.InvariantCulture), start));
    }

    private static ulong Of(ReadOnlySpan<char> text, ulong number)
    {
        foreach (var c in text)
        {
            number = (number ^ c) * FnvPrime;
        }

        return number;
    }

    // Every bit of a number in every bit of the answer (the last step of MurmurHash3).
    private static ulong Mixed(ulong number)
    {
        number = (number ^ (number >> 33)) * 0xFF51AFD7ED558CCD;
        number = (number ^ (number >> 33)) * 0xC4CEB9FE1A85EC53;
        return number ^ (number >> 33);
    }
}
