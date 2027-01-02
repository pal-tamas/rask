using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
            if (_versions.Count == 0)
            {
                return 0;
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Span<byte> row = stackalloc byte[sizeof(ulong) + sizeof(int)];
            foreach (var (number, version) in _versions.OrderBy(static one => one.Key))
            {
                BinaryPrimitives.WriteUInt64LittleEndian(row, number);
                BinaryPrimitives.WriteInt32LittleEndian(row[sizeof(ulong)..], version);
                hash.AppendData(row);
            }

            return BinaryPrimitives.ReadUInt64LittleEndian(hash.GetHashAndReset());
        }
    }

    /// <summary>The rows the page rooted at <paramref name="root" /> shows.</summary>
    internal static ShownRows Of(Component root)
    {
        var rows = new ShownRows([]);
        foreach (var (_, note) in ShownVersions.Of(root).AllNotes())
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

    private static ulong NumberOf(Type type, object key)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{type.FullName}\n{key}")), hash);
        return BinaryPrimitives.ReadUInt64LittleEndian(hash);
    }
}
