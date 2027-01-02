using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rask.Core.Live;

namespace Rask.Site;

/// <summary>
///     The text of each page of the docs, beside the page: <c>docs/routing/article.html</c>. The publish draws it once, into the page, and cuts it out again here;
///     the app fetches it as a reader moves there, and carries neither the Markdown nor what reads it. Run from source and in the tests, the app draws them itself.
/// </summary>
internal static class PageTexts
{
    /// <summary>The list of them all with a mark that changes with the text: what texts.js keeps for a reader who goes offline.</summary>
    internal const string List = "docs/articles.json";

    // Around each of the two parts in the published page: the text, and the links to its sections.
    private const string TextStart = "<!--text-->";
    private const string TextEnd = "<!--/text-->";
    private const string SectionsStart = "<!--sections-->";
    private const string SectionsEnd = "<!--/sections-->";

    // Between the two in the file.
    private const string Then = "<!--then-->";

    private static readonly Dictionary<string, PageTextParts> Known = new(StringComparer.Ordinal);

    /// <summary>Whether the texts are fetched, as in the published app: set as it is published, so that the other way is trimmed away.</summary>
    [FeatureSwitchDefinition("Rask.Site.TextsAreFetched")]
    [SupportedOSPlatformGuard("browser")]
    internal static bool AreFetched => AppContext.TryGetSwitch("Rask.Site.TextsAreFetched", out var fetched) && fetched;

    internal static Component Text(Component text) => Within(TextStart, text, TextEnd);

    internal static Component Sections(Component sections) => Within(SectionsStart, sections, SectionsEnd);

    /// <summary>The parts of a page that is known already, or null.</summary>
    internal static PageTextParts? Find(string address) => Known.GetValueOrDefault(address);

    internal static void Keep(string address, PageTextParts parts) => Known[address] = parts;

    /// <summary>The parts of the page at <paramref name="address" />, from beside it.</summary>
    /// <exception cref="HttpRequestException">They cannot be had: no connection, or no such file.</exception>
    internal static async Task<PageTextParts> Fetch(HttpClient http, string address)
    {
        var file = await http.GetStringAsync(new Uri(File(address), UriKind.Relative)).ConfigureAwait(true);
        var parts = file.Split(Then) is [var text, var sections] ? new PageTextParts(text, sections) : throw new HttpRequestException($"{File(address)} is no text of a page.");
        Keep(address, parts);
        return parts;
    }

    /// <summary>Cuts the two parts out of every published page that has them and writes each pair beside its page, and the list of them all.</summary>
    /// <returns>How many pages have a text.</returns>
    internal static int WriteAll(string root, IEnumerable<string> addresses)
    {
        var marks = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var address in addresses)
        {
            var page = Path.Combine(root, address.TrimStart('/'), "index.html");
            var parts = Cut(System.IO.File.ReadAllText(page)) ?? throw new InvalidOperationException($"{page} has no text to cut out.");
            var file = parts.Text + Then + parts.Sections;
            System.IO.File.WriteAllText(Path.Combine(root, File(address)), file);
            marks.Add($"{LiveOptions.PathBase}/{File(address)}", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(file)))[..12]);
        }

        using var list = System.IO.File.Create(Path.Combine(root, List));
        using var json = new Utf8JsonWriter(list);
        json.WriteStartObject();
        foreach (var (file, mark) in marks)
        {
            json.WriteString(file, mark);
        }

        json.WriteEndObject();
        return marks.Count;
    }

    /// <summary>The two parts of a published page, or null where it has none.</summary>
    /// <exception cref="InvalidOperationException">A part asks for the app: what is fetched later has none of its handlers.</exception>
    internal static PageTextParts? Cut(string page)
    {
        if (Between(page, TextStart, TextEnd) is not { } text || Between(page, SectionsStart, SectionsEnd) is not { } sections)
        {
            return null;
        }

        return (text + sections).Contains("data-rask-on-", StringComparison.Ordinal)
            ? throw new InvalidOperationException("A page's text has something in it that only the running app answers.")
            : new PageTextParts(text, sections);
    }

    private static string File(string address) => address.TrimStart('/') + "/article.html";

    private static string? Between(string page, string start, string end)
    {
        var from = page.IndexOf(start, StringComparison.Ordinal);
        var to = from < 0 ? -1 : page.IndexOf(end, from, StringComparison.Ordinal);
        return to < 0 ? null : page[(from + start.Length)..to];
    }

    private static Component Within(string start, Component part, string end) => [Raw.Value(start), part, Raw.Value(end)];
}
