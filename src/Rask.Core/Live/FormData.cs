using System.Collections;
using System.Text.Json;
using Rask.Core.Forms;

namespace Rask.Core.Live;

/// <summary>What a form posted, by the names of its controls: the web's own <c>FormData</c>.</summary>
/// <remarks>Several controls may post under one name, the ticked boxes of one question for example: <see cref="GetAll" /> gives them all, <see cref="Get" /> the first.</remarks>
#pragma warning disable CA1710 // mirrors the web platform's FormData (contributing/api-style.md)
public sealed class FormData : IReadOnlyDictionary<string, string>
#pragma warning restore CA1710
{
    /// <summary>The hidden field a form of a first page carries for a post without the page's runtime.</summary>
    internal const string StampField = "__rask";

    private static readonly IReadOnlyList<IRaskFile> EmptyFiles = Array.Empty<IRaskFile>();

    private readonly IReadOnlyDictionary<string, string> _values;

    // The names that posted more than one value.
    private readonly Dictionary<string, string[]> _several = new(StringComparer.Ordinal);

    public FormData(IReadOnlyDictionary<string, string> values)
        : this(values, new Dictionary<string, IReadOnlyList<IRaskFile>>(StringComparer.Ordinal))
    {
    }

    public FormData(
        IReadOnlyDictionary<string, string> values,
        IReadOnlyDictionary<string, IReadOnlyList<IRaskFile>> files)
    {
        _values = values;
        FilesByField = files;
    }

    internal IReadOnlyDictionary<string, IReadOnlyList<IRaskFile>> FilesByField { get; }

    public string this[string key] => _values[key];
    public IEnumerable<string> Keys => _values.Keys;
    public IEnumerable<string> Values => _values.Values;
    public int Count => _values.Count;
    public bool ContainsKey(string key) => _values.ContainsKey(key);
    public bool TryGetValue(string key, out string value) => _values.TryGetValue(key, out value!);
    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => _values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The value posted under <paramref name="key" />, the first of several, or an empty string.</summary>
    public string Get(string key) => _values.TryGetValue(key, out var v) ? v : string.Empty;

    /// <summary>Every value posted under <paramref name="key" />, in the order of the page; none when the name posted nothing.</summary>
    public IReadOnlyList<string> GetAll(string key)
    {
        if (_several.TryGetValue(key, out var all))
        {
            return all;
        }

        return _values.TryGetValue(key, out var only) ? [only] : [];
    }

    public IReadOnlyList<IRaskFile> Files(string key) =>
        FilesByField.TryGetValue(key, out var f) ? f : EmptyFiles;

    public bool HasFiles(string key) => FilesByField.TryGetValue(key, out var f) && f.Count > 0;

    internal static FormData FromJson(JsonElement payload)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        var fileDict = new Dictionary<string, IReadOnlyList<IRaskFile>>(StringComparer.Ordinal);
        var data = new FormData(dict, fileDict);
        if (payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("form", out var form)
            && form.ValueKind == JsonValueKind.Object)
        {
            var backend = FileListReader.ResolveBackend();
            // The stamp is the page's own: no field of the app's.
            foreach (var entry in form.EnumerateObject().Where(static entry => !entry.NameEquals(StampField)))
            {
                if (string.Equals(entry.Name, "__files", StringComparison.Ordinal))
                {
                    if (backend is null || entry.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    foreach (var fileField in entry.Value.EnumerateObject())
                    {
                        if (fileField.Value.ValueKind != JsonValueKind.Array)
                        {
                            continue;
                        }

                        var list = new List<IRaskFile>(fileField.Value.GetArrayLength());
                        foreach (var meta in fileField.Value.EnumerateArray())
                        {
                            if (meta.ValueKind != JsonValueKind.Object)
                            {
                                continue;
                            }

                            list.Add(backend.Create(meta));
                        }

                        fileDict[fileField.Name] = list;
                    }

                    continue;
                }

                if (entry.Value.ValueKind == JsonValueKind.Array && entry.Value.GetArrayLength() > 0)
                {
                    string[] all = [.. entry.Value.EnumerateArray().Select(Said)];
                    data._several[entry.Name] = all;
                    dict[entry.Name] = all[0];
                    continue;
                }

                dict[entry.Name] = Said(entry.Value);
            }
        }

        return data;
    }

    private static string Said(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => string.Empty,
        _ => value.GetRawText(),
    };
}
