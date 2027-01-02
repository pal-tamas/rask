using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Rask.Core.Phones;

/// <summary>
///     Every region's phone numbers, from Google's libphonenumber metadata (<c>scripts/upstream/phonenumbers.py</c>
///     follows its releases into <c>PhoneMetadata.g.cs</c>).
/// </summary>
/// <remarks>
///     <para>
///         The generated file is one UTF-8 literal, a region to a line, its fields cut on <c>;</c>: the region (<c>001</c>
///         for a calling code of none), its calling code, international prefix, national prefix, the national prefix
///         as it is typed and its transform, the leading digits that pick it out of a shared calling code, <c>1</c> for
///         the region a shared calling code is formatted by, the pattern and lengths of all its numbers; then, for each
///         <see cref="PhoneNumberType" /> up to <see cref="PhoneNumberType.Voicemail" />, its pattern, lengths and an
///         example; then its formats, four fields each: pattern, leading digits, the national format (national prefix
///         in it) and the international one (empty: never written from abroad).
///     </para>
///     <para>
///         Only the line index is read up front. A region's line becomes a <see cref="PhoneRegion" /> the first time a
///         number of it is asked about, and each of its patterns a <see cref="System.Text.RegularExpressions.Regex" />
///         the first time a number is held to it.
///     </para>
/// </remarks>
internal static partial class PhoneMetadata
{
    private const int HeadFields = 8;

    private static readonly LineIndex Index = LineIndex.Build();

    // Each line's region once it is read, written by whichever thread reads it first.
    private static readonly PhoneRegion?[] ReadRegions = new PhoneRegion?[Index.Spans.Length];

    /// <summary>The region of a CLDR region code (<c>HU</c>), in any letter case; null for one the metadata has not.</summary>
    public static PhoneRegion? Region(string id) =>
        Index.ById.TryGetValue(id, out var line) ? At(line) : null;

    /// <summary>The region a calling code's numbers are formatted by (the US for +1); null for no such calling code.</summary>
    public static PhoneRegion? Main(int callingCode) =>
        Index.ByCallingCode.TryGetValue(callingCode, out var lines) ? At(lines[0]) : null;

    /// <summary>The regions that share <paramref name="callingCode" />, the one it is formatted by first.</summary>
    public static IEnumerable<PhoneRegion> ForCallingCode(int callingCode)
    {
        if (!Index.ByCallingCode.TryGetValue(callingCode, out var lines))
        {
            yield break;
        }

        foreach (var line in lines)
        {
            yield return At(line);
        }
    }

    /// <summary>Whether a calling code is one there is.</summary>
    public static bool IsCallingCode(int callingCode) => Index.ByCallingCode.ContainsKey(callingCode);

    /// <summary>Every region, and every calling code of none, in the metadata's order.</summary>
    public static IEnumerable<PhoneRegion> All()
    {
        for (var line = 0; line < Index.Spans.Length; line++)
        {
            yield return At(line);
        }
    }

    private static PhoneRegion At(int line)
    {
        if (Volatile.Read(ref ReadRegions[line]) is { } read)
        {
            return read;
        }

        var (start, length) = Index.Spans[line];
        var region = PhoneRegion.Read(Encoding.UTF8.GetString(Lines.Slice(start, length)));
        return Interlocked.CompareExchange(ref ReadRegions[line], region, null) ?? region;
    }

    // Where each line is, and the head fields every lookup needs: its region, its calling code, whether it is the main one.
    private sealed class LineIndex
    {
        private LineIndex((int Start, int Length)[] spans, FrozenDictionary<string, int> byId, FrozenDictionary<int, int[]> byCallingCode)
        {
            Spans = spans;
            ById = byId;
            ByCallingCode = byCallingCode;
        }

        public (int Start, int Length)[] Spans { get; }

        public FrozenDictionary<string, int> ById { get; }

        public FrozenDictionary<int, int[]> ByCallingCode { get; }

        public static LineIndex Build()
        {
            var lines = Lines;
            var spans = new List<(int Start, int Length)>(256);
            var byId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var byCallingCode = new Dictionary<int, List<int>>();
            for (var start = 0; start < lines.Length;)
            {
                var end = lines[start..].IndexOf((byte)'\n');
                var length = end < 0 ? lines.Length - start : end;
                var line = lines.Slice(start, length).TrimEnd((byte)'\r');
                if (!line.IsEmpty)
                {
                    Add(Head(line), spans.Count, byId, byCallingCode);
                    spans.Add((start, line.Length));
                }

                start += length + 1;
            }

            return new LineIndex(
                [.. spans],
                byId.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
                byCallingCode.ToFrozenDictionary(pair => pair.Key, pair => pair.Value.ToArray()));
        }

        private static string[] Head(ReadOnlySpan<byte> line)
        {
            var cut = 0;
            for (var field = 0; field < HeadFields && cut < line.Length; field++)
            {
                var next = line[cut..].IndexOf((byte)';');
                cut = next < 0 ? line.Length : cut + next + 1;
            }

            return Encoding.UTF8.GetString(line[..cut]).Split(';');
        }

        private static void Add(string[] head, int line, Dictionary<string, int> byId, Dictionary<int, List<int>> byCallingCode)
        {
            var (id, callingCode, main) = (head[0], int.Parse(head[1], NumberStyles.None, CultureInfo.InvariantCulture), head[7].Length > 0);
            if (!string.Equals(id, "001", StringComparison.Ordinal))
            {
                byId[id] = line;
            }

            if (!byCallingCode.TryGetValue(callingCode, out var regions))
            {
                byCallingCode[callingCode] = regions = [];
            }

            if (main)
            {
                regions.Insert(0, line);
            }
            else
            {
                regions.Add(line);
            }
        }
    }
}
